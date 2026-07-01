using Microsoft.Extensions.Logging;
using Unclassified.TimeData.Storage;

namespace Unclassified.TimeData.Calculations;

/// <summary>
/// A calculation that measures how long a condition stays continuously true, in seconds. The
/// instruction's returned number is read as a condition (zero is false, non-zero finite is true,
/// "nothing"/failure is unknown). A false-to-true change starts an episode; the ending change
/// writes exactly one record with the elapsed seconds, stamped at the episode end.
/// </summary>
/// <remarks>
/// <para>
/// This is different from the <see cref="Aggregations.DurationAggregator"/>: the aggregator
/// measures the fraction of each fixed interval spent in a value range, whereas this calculation
/// measures the uninterrupted, continuous length of a true stretch, independent of any interval
/// grid. The destination must therefore be a flexible time series.
/// </para>
/// <para>
/// This calculation deals in times, not values, so it ignores source ratings, missing and
/// implausible entirely and uses only the <see cref="TimeValueFlags.Incomplete"/> and
/// <see cref="TimeValueFlags.Provisional"/> flags.
/// </para>
/// <para>
/// While an episode is open the live running length is emitted through the destination series as a
/// provisional, non-persisted record (revoked and re-emitted as it grows), so the host has a single
/// consumption channel without the running value being written to the file. At clean shutdown (in
/// <see cref="Dispose"/>) a single checkpoint record is persisted so the calculation can resume
/// cheaply on restart.
/// </para>
/// </remarks>
public class ContinuousDurationCalculation : Calculation
{
	// More specific type than in base class
	private readonly FileFlexibleTimeSeries destination;

	private bool isEpisodeOpen;
	private DateTime episodeStart;
	private bool isEpisodeIncomplete;
	private DateTime runningValueTime = DateTime.MinValue;

	/// <summary>
	/// While set, the episode state machine runs without emitting the transient running values
	/// (used during reconstruction and recompute, where only the persisted finals matter). The live
	/// running value is published once at the end of the replay.
	/// </summary>
	private bool isReplayMode;

	/// <summary>
	/// Initializes a new instance of the <see cref="ContinuousDurationCalculation"/> class.
	/// </summary>
	/// <param name="sources">The source time series the condition is calculated from. May be empty
	///   for a rule that depends only on time.</param>
	/// <param name="destination">The flexible destination time series the durations are written
	///   into. Episodes have arbitrary lengths and ends, so a fixed grid does not apply.</param>
	/// <param name="instruction">The host-supplied rule that turns the source values (and the
	///   target time) into one number, or "nothing". The returned number is read as a condition.</param>
	/// <param name="triggers">The trigger settings (source triggering, coalescing delay, timer
	///   interval) that determine when the condition is evaluated. The coalescing delay is a
	///   correctness feature here: it holds evaluation until a burst of near-simultaneous source
	///   updates settles, so a comparison across sources stays coherent and does not wrongly
	///   interrupt an episode.</param>
	/// <param name="logger">An optional logger used at warning level to report instruction
	///   failures. When <see langword="null"/>, such failures are silent.</param>
	/// <exception cref="ArgumentException">The parameters fail the structural checks (see
	///   <see cref="Validate"/>).</exception>
	public ContinuousDurationCalculation(
		IReadOnlyList<TimeSeries> sources,
		FileFlexibleTimeSeries destination,
		CalculationInstruction instruction,
		CalculationTriggerConfig triggers,
		ILogger? logger = null)
		: base(sources, destination, instruction, triggers, logger)
	{
		this.destination = destination;

		// MaxContinuousDowntime is an init property and is not yet set here, so only the trigger and
		// destination structure are validated now; the downtime value is re-validated in Initialize.
		var result = Validate(sources, destination, triggers, MaxContinuousDowntime);
		if (!result.IsValid)
			throw new ArgumentException(result.Message);
	}

	/// <summary>
	/// Gets the longest application-restart downtime that an episode is still treated as
	/// continuous. A downtime no longer than this resumes the open episode from the checkpoint; a
	/// longer downtime finalizes the checkpoint as an incomplete record and goes live fresh.
	/// </summary>
	public Duration MaxContinuousDowntime { get; init; }

	/// <summary>
	/// Gets or sets the host's current time to use when <see cref="Initialize"/> measures the
	/// restart downtime against the checkpoint (see <see cref="MaxContinuousDowntime"/>). Set it
	/// before calling <see cref="Initialize"/>. Not used afterwards.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The checkpoint is stamped at the moment the calculation had advanced to at shutdown, so the
	/// downtime is <c>InitializationTime - checkpointTime</c>. Providing the real wall-clock time
	/// here makes that a true "how long was the app asleep" measure. For this to reflect real time,
	/// the host must also advance the calculation to the current time before <see cref="Dispose"/>
	/// (e.g. by calling <see cref="Tick"/> with the current time), so the checkpoint is stamped at
	/// the shutdown moment rather than at the last source record.
	/// </para>
	/// <para>
	/// When <see langword="null"/> (the default), the downtime is measured against the latest
	/// source record instead. That stays fully deterministic but does not reflect real sleep time,
	/// so a long idle downtime with unchanged source data is treated as continuous. The value is
	/// used only at <see cref="Initialize"/> time; it is not a live clock.
	/// </para>
	/// </remarks>
	public DateTime? InitializationTime { get; init; }

	/// <summary>
	/// Runs the same structural checks as the constructor without touching any data or building
	/// anything, so a host can validate a proposed edit before committing it. It cannot inspect the
	/// instruction's formula (it is opaque); it validates the structural parameters the host
	/// derived from it (declared sources, triggers, destination compatibility).
	/// </summary>
	/// <param name="sources">The source time series the condition is calculated from.</param>
	/// <param name="destination">The flexible destination time series.</param>
	/// <param name="triggers">The trigger settings that determine when the condition is evaluated.</param>
	/// <param name="maxContinuousDowntime">The longest downtime still treated as continuous.</param>
	/// <returns>A successful result, or a failure carrying a human-readable message.</returns>
	public static CalculationValidationResult Validate(
		IReadOnlyList<TimeSeries> sources,
		FileFlexibleTimeSeries destination,
		CalculationTriggerConfig triggers,
		Duration maxContinuousDowntime)
	{
		if (sources is null)
			return CalculationValidationResult.Failure("The sources must not be null.");
		if (destination is null)
			return CalculationValidationResult.Failure("The destination must not be null.");
		if (triggers is null)
			return CalculationValidationResult.Failure("The triggers must not be null.");

		var triggerResult = triggers.Validate();
		if (!triggerResult.IsValid)
			return triggerResult;

		if (maxContinuousDowntime.IsAnyNegative)
			return CalculationValidationResult.Failure("The maximum continuous downtime must not be negative.");

		return CalculationValidationResult.Success;
	}

	/// <inheritdoc/>
	public override void Initialize()
	{
		lock (locker)
		{
			var result = Validate(Sources, destination, Triggers, MaxContinuousDowntime);
			if (!result.IsValid)
				throw new ArgumentException(result.Message);

			advancedTo = GetLatestSourceRecordTime();
			if (InitializationTime is DateTime initTime)
			{
				// The host provided the current wall-clock time so the restart downtime is measured
				// against real time rather than the latest source record
				Destination.AdaptTimeZone(ref initTime, useUniversalTime: true);
				if (initTime > advancedTo)
					advancedTo = initTime;
			}
			ResetEpisodeState();

			var lastRecord = Destination.GetLatest(DateTime.MaxValue, 1).FirstOrDefault(TimeValue.Empty);
			if (lastRecord.IsEmpty)
			{
				ReconstructFromScratch();
			}
			else
			{
				var lastTime = lastRecord.Time;   // read methods return UTC times
				lastResultTime = lastTime;

				if (lastRecord.IsProvisional)
					ResumeFromCheckpoint(lastRecord, lastTime);
				else
					GoLiveFromCurrentCondition();
			}

			SubscribeToSources();
			isInitialized = true;
		}
	}

	/// <inheritdoc/>
	/// <remarks>
	/// Re-evaluates the condition as of <paramref name="currentTime"/> (catching a time-dependent
	/// transition that no source change would signal) and either finalizes the episode (just turned
	/// false or unknown) or refreshes the live running value. A tick never stores a value by
	/// itself.
	/// </remarks>
	public override void Tick(DateTime currentTime)
	{
		lock (locker)
		{
			if (IsDisposed)
				return;

			var currentTimeUtc = currentTime;
			Destination.AdaptTimeZone(ref currentTimeUtc, useUniversalTime: true);
			if (currentTimeUtc > advancedTo)
				advancedTo = currentTimeUtc;

			FlushPendingGroup();

			if (currentTimeUtc < lastResultTime)
				return;
			Step(currentTimeUtc, EvaluateCondition(currentTimeUtc));
			if (currentTimeUtc > lastResultTime)
				lastResultTime = currentTimeUtc;
		}
	}

	/// <inheritdoc/>
	public override void Recalculate(DateTime fromTime)
	{
		lock (locker)
		{
			if (advancedTo == DateTime.MinValue)
				return;

			var from = fromTime;
			Destination.AdaptTimeZone(ref from, useUniversalTime: true);
			var lengthFloor = advancedTo - Destination.Config.Length;
			if (from < lengthFloor)
				from = lengthFloor;

			bool wasSubscribed = IsSubscribed;
			if (wasSubscribed)
				UnsubscribeFromSources();
			SetReplayActive(true);
			try
			{
				RecomputeFrom(from);
			}
			finally
			{
				SetReplayActive(false);
				if (wasSubscribed)
					SubscribeToSources();
			}
		}
	}

	/// <inheritdoc/>
	/// <remarks>
	/// <para>
	/// On clean shutdown this revokes the live running value and writes one persistent checkpoint
	/// record marked <see cref="TimeValueFlags.Provisional"/> at the shutdown time, so the
	/// calculation can resume cheaply on the next start-up.
	/// </para>
	/// <para>
	/// The checkpoint is stamped at the moment the calculation has advanced to; to have the restart
	/// downtime reflect real time, the host should advance it to the current time first (e.g. call
	/// <see cref="Tick"/> with the current time) and set <see cref="InitializationTime"/> on the
	/// next start-up. See <see cref="InitializationTime"/>.
	/// </para>
	/// </remarks>
	public override void Dispose()
	{
		lock (locker)
		{
			if (IsDisposed)
				return;

			// Close any pending coalescing burst so its evaluation (which may finalize or refresh)
			// is not dropped on teardown
			FlushPendingGroup();

			RevokeRunningValue();

			if (advancedTo != DateTime.MinValue)
			{
				if (isEpisodeOpen)
				{
					// An open episode is not otherwise persisted: checkpoint the running seconds.
					// No persisted record sits at advancedTo (running values are non-persisted), so
					// this cannot collide.
					double value = (advancedTo - episodeStart).TotalSeconds;
					if (value < 0)
						value = 0;
					var flags = TimeValueFlags.Provisional;
					if (isEpisodeIncomplete)
						flags |= TimeValueFlags.Incomplete;
					Destination.AddOrUpdate(new TimeValue(advancedTo, value, flags));
				}
				else if (Destination.Get(advancedTo).IsEmpty)
				{
					// Idle at shutdown: record that the condition was false (-1). Skip it when a
					// persisted record already sits at advancedTo (e.g. the last source record just
					// finalized an episode there) so the real final is not overwritten; a restart
					// from that final re-evaluates the current condition and stays idle anyway.
					Destination.AddOrUpdate(new TimeValue(advancedTo, -1, TimeValueFlags.Provisional));
				}
			}

			UnsubscribeFromSources();
			StopCoalescingTimer();
			MarkDisposed();
		}
		GC.SuppressFinalize(this);
	}

	#region Trigger handling

	/// <inheritdoc/>
	protected override void OnSourceTriggerMoment(DateTime triggerTimeUtc)
	{
		Step(triggerTimeUtc, EvaluateCondition(triggerTimeUtc));
	}

	/// <inheritdoc/>
	protected override void ReplayFrom(DateTime fromTimeUtc)
	{
		var from = fromTimeUtc;
		// Extend back to the real start of the currently open episode so a late correction within
		// it keeps its known start instead of being re-flagged as incomplete.
		if (isEpisodeOpen && episodeStart < from)
			from = episodeStart;

		// The live running value sits outside the persisted range; revoke it before reconstructing
		RevokeRunningValue();

		SetReplayActive(true);
		try
		{
			RecomputeFrom(from);
		}
		finally
		{
			SetReplayActive(false);
		}
	}

	/// <summary>
	/// Steps the episode state machine for one evaluated moment (spec §5.1, §6.2).
	/// </summary>
	private void Step(DateTime atTimeUtc, ConditionState state)
	{
		if (isEpisodeOpen)
		{
			switch (state)
			{
				case ConditionState.True:
					RefreshRunningValue(atTimeUtc);
					break;
				case ConditionState.False:
					FinalizeEpisode(atTimeUtc, markIncomplete: false);
					break;
				case ConditionState.Unknown:
					FinalizeEpisode(atTimeUtc, markIncomplete: true);
					break;
			}
		}
		else if (state == ConditionState.True)
		{
			StartEpisode(atTimeUtc, incomplete: false);
		}
	}

	private void StartEpisode(DateTime startTimeUtc, bool incomplete)
	{
		isEpisodeOpen = true;
		episodeStart = startTimeUtc;
		isEpisodeIncomplete = incomplete;
		runningValueTime = DateTime.MinValue;
		if (!isReplayMode)
			EmitRunningValue(startTimeUtc, 0, incomplete);
	}

	private void RefreshRunningValue(DateTime atTimeUtc)
	{
		if (isReplayMode)
			return;
		double seconds = (atTimeUtc - episodeStart).TotalSeconds;
		if (seconds < 0)
			seconds = 0;
		EmitRunningValue(atTimeUtc, seconds, isEpisodeIncomplete);
	}

	private void FinalizeEpisode(DateTime endTimeUtc, bool markIncomplete)
	{
		RevokeRunningValue();
		double seconds = (endTimeUtc - episodeStart).TotalSeconds;
		if (seconds < 0)
			seconds = 0;
		var flags = TimeValueFlags.Unrated;
		if (markIncomplete || isEpisodeIncomplete)
			flags |= TimeValueFlags.Incomplete;
		Destination.AddOrUpdate(new TimeValue(endTimeUtc, seconds, flags));
		isEpisodeOpen = false;
		isEpisodeIncomplete = false;
	}

	private void EmitRunningValue(DateTime atTimeUtc, double seconds, bool incomplete)
	{
		RevokeRunningValue();
		var flags = TimeValueFlags.Provisional;
		if (incomplete)
			flags |= TimeValueFlags.Incomplete;
		Destination.AddOrUpdate(new TimeValue(atTimeUtc, seconds, flags), ProcessingFlags.DoNotPersist);
		runningValueTime = atTimeUtc;
	}

	private void RevokeRunningValue()
	{
		if (runningValueTime != DateTime.MinValue)
		{
			Destination.AddOrUpdate(TimeValue.EmptyFor(runningValueTime), ProcessingFlags.DoNotPersist);
			runningValueTime = DateTime.MinValue;
		}
	}

	private void ResetEpisodeState()
	{
		isEpisodeOpen = false;
		episodeStart = default;
		isEpisodeIncomplete = false;
		runningValueTime = DateTime.MinValue;
	}

	#endregion Trigger handling

	#region Reconstruction and restart

	private void ReconstructFromScratch()
	{
		if (Sources.Count == 0 || advancedTo == DateTime.MinValue)
			return;   // driven purely by Tick

		var startPoint = GetStartPoint();
		if (startPoint == DateTime.MaxValue)
			return;   // a source has no data yet

		var horizon = startPoint;
		var lengthFloor = advancedTo - Destination.Config.Length;
		if (lengthFloor > horizon)
			horizon = lengthFloor;

		SetReplayActive(true);
		try
		{
			Reconstruct(horizon, advancedTo, firstObservedIsRealStart: false);
		}
		finally
		{
			SetReplayActive(false);
		}
	}

	private void ResumeFromCheckpoint(TimeValue checkpoint, DateTime checkpointTimeUtc)
	{
		double checkpointValue = checkpoint.Value;
		var downtime = advancedTo - checkpointTimeUtc;

		if (downtime <= ToTimeSpan(MaxContinuousDowntime))
		{
			// Resume from the checkpoint, then delete it
			Destination.AddOrUpdate(TimeValue.EmptyFor(checkpointTimeUtc));
			if (checkpointValue >= 0)
			{
				isEpisodeOpen = true;
				episodeStart = checkpointTimeUtc - TimeSpan.FromSeconds(checkpointValue);
				isEpisodeIncomplete = checkpoint.IsIncomplete;
				runningValueTime = DateTime.MinValue;
				// Publish the live running value for the resumed episode at the current moment
				double seconds = (advancedTo - episodeStart).TotalSeconds;
				if (seconds < 0)
					seconds = 0;
				EmitRunningValue(advancedTo, seconds, isEpisodeIncomplete);
			}
			// checkpointValue < 0: the condition was false at shutdown, stay idle
		}
		else
		{
			// The gap is too long to be sure the condition stayed continuous: turn the checkpoint
			// into a final record and go live fresh
			if (checkpointValue >= 0)
			{
				// End the episode at the checkpoint time with the running seconds, marked Incomplete
				Destination.AddOrUpdate(new TimeValue(checkpointTimeUtc, checkpointValue, TimeValueFlags.Incomplete));
			}
			else
			{
				// Nothing to finalize, just delete the checkpoint
				Destination.AddOrUpdate(TimeValue.EmptyFor(checkpointTimeUtc));
			}
		}

		// If no open episode was resumed (idle resume, or a too-long gap finalized above), go live
		// like a fresh start so a currently-true condition opens an Incomplete episode immediately
		// instead of being missed until the next source record (gap fix, mirrors the final-record path).
		if (!isEpisodeOpen)
			GoLiveFromCurrentCondition();
	}

	/// <summary>
	/// Goes live from the current condition without reconstructing history: if the condition is
	/// already true as of <see cref="advancedTo"/>, opens an episode whose real start is unknown and
	/// is therefore marked Incomplete (spec §5.7). Used both when the latest record is a final and
	/// after a checkpoint resume that left no open episode (idle, or a too-long gap finalized as
	/// Incomplete), so a currently-true condition is detected immediately rather than only on the next
	/// source record.
	/// </summary>
	private void GoLiveFromCurrentCondition()
	{
		if (advancedTo == DateTime.MinValue)
			return;
		if (EvaluateCondition(advancedTo) == ConditionState.True)
			StartEpisode(advancedTo, incomplete: true);
		// The calculation has now advanced to the current moment, so later records before it are late.
		if (advancedTo > lastResultTime)
			lastResultTime = advancedTo;
	}

	/// <summary>
	/// Clears the persisted destination records from <paramref name="fromUtc"/> onward and
	/// reconstructs the episode timeline over <c>[fromUtc, advancedTo]</c>.
	/// </summary>
	private void RecomputeFrom(DateTime fromUtc)
	{
		bool realStart = isEpisodeOpen && episodeStart >= fromUtc;
		foreach (var record in Destination.GetRange(fromUtc, advancedTo).ToList())
		{
			Destination.AddOrUpdate(TimeValue.EmptyFor(record.Time));
		}
		Reconstruct(fromUtc, advancedTo, firstObservedIsRealStart: realStart);
	}

	/// <summary>
	/// Reconstructs the episode timeline over the window by replaying the trigger moments. The
	/// first observed moment seeds the initial state; if the condition is already true there, the
	/// episode is marked incomplete unless <paramref name="firstObservedIsRealStart"/> says its
	/// start is known (spec §5.7 first-observed-true edge).
	/// </summary>
	private void Reconstruct(DateTime fromUtc, DateTime toUtc, bool firstObservedIsRealStart)
	{
		ResetEpisodeState();
		if (toUtc < fromUtc)
			return;

		isReplayMode = true;
		try
		{
			if (EvaluateCondition(fromUtc) == ConditionState.True)
				StartEpisode(fromUtc, incomplete: !firstObservedIsRealStart);
			lastResultTime = fromUtc;

			var triggerTimes = new SortedSet<DateTime>();
			foreach (var time in ComputeSourceTriggerTimes(fromUtc, toUtc))
			{
				triggerTimes.Add(time);
			}
			foreach (var time in ComputeTimerTickTimes(fromUtc, toUtc))
			{
				triggerTimes.Add(time);
			}

			foreach (var time in triggerTimes)
			{
				if (time <= fromUtc)
					continue;
				Step(time, EvaluateCondition(time));
				if (time > lastResultTime)
					lastResultTime = time;
			}
		}
		finally
		{
			isReplayMode = false;
		}

		// Publish the live running value for the episode left open by the reconstruction.
		if (isEpisodeOpen)
		{
			double seconds = (advancedTo - episodeStart).TotalSeconds;
			if (seconds < 0)
				seconds = 0;
			EmitRunningValue(advancedTo, seconds, isEpisodeIncomplete);
		}
	}

	private static TimeSpan ToTimeSpan(Duration duration) =>
		new(duration.Ticks + duration.Months * 30 * TimeSpan.TicksPerDay);

	#endregion Reconstruction and restart
}
