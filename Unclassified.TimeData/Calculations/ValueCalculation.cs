using Microsoft.Extensions.Logging;
using Unclassified.TimeData.Storage;

namespace Unclassified.TimeData.Calculations;

/// <summary>
/// A calculation that produces a new value for each result moment: it uses every source's value as
/// of the target time, calls the instruction, and writes the returned number. If a source is
/// missing or the instruction returns "nothing", no record is written; on a recompute an existing
/// record at that time is deleted.
/// </summary>
/// <remarks>
/// <para>
/// A <see cref="FileFlexibleTimeSeries"/> is always a valid destination. A
/// <see cref="FixedTimeSeries"/> is a permitted optimization, allowed only when every trigger
/// moment is guaranteed to land on one regular grid (grid-aligned triggering and mutually divisible
/// intervals), with the destination grid equal to the finest participating interval. The
/// constructor validates this and throws on a mismatch; <see cref="Validate"/> performs the same
/// checks without building anything.
/// </para>
/// <para>
/// A value calculation does not produce a separate minimum/maximum range. The library derives the
/// result's quality flags from the participating sources using the aggregators' propagation rules.
/// </para>
/// </remarks>
public class ValueCalculation : Calculation
{
	/// <summary>
	/// The UTC time of the latest interval-aligned timer tick already produced, so <see cref="Tick"/>
	/// continues the grid fill from there. <see cref="DateTime.MinValue"/> until the first tick.
	/// </summary>
	private DateTime lastTickTime = DateTime.MinValue;

	/// <summary>
	/// Initializes a new instance of the <see cref="ValueCalculation"/> class.
	/// </summary>
	/// <param name="sources">The source time series the results are calculated from. May be empty
	///   for a rule that depends only on time.</param>
	/// <param name="destination">The destination time series the results are written into. A
	///   flexible series is always allowed; a fixed series only when the triggers and intervals
	///   guarantee a single regular grid (see the class remarks).</param>
	/// <param name="instruction">The host-supplied rule that turns the source values (and the
	///   target time) into one number, or "nothing".</param>
	/// <param name="triggers">The trigger settings (source triggering, coalescing delay, timer
	///   interval) that determine when a result is produced.</param>
	/// <param name="logger">An optional logger used at warning level to report instruction
	///   failures. When <see langword="null"/>, such failures are silent.</param>
	/// <exception cref="ArgumentException">The parameters fail the structural checks (see
	///   <see cref="Validate"/>).</exception>
	public ValueCalculation(
		IReadOnlyList<TimeSeries> sources,
		TimeSeries destination,
		CalculationInstruction instruction,
		CalculationTriggerConfig triggers,
		ILogger? logger = null)
		: base(sources, destination, instruction, triggers, logger)
	{
		var result = Validate(sources, destination, triggers);
		if (!result.IsValid)
			throw new ArgumentException(result.Message);
	}

	/// <summary>
	/// Runs the same structural checks as the constructor without touching any data or building
	/// anything, so a host can validate a proposed edit before committing it. It cannot inspect the
	/// instruction's formula (it is opaque); it validates the structural parameters the host
	/// derived from it (declared sources, triggers, destination compatibility).
	/// </summary>
	/// <param name="sources">The source time series the results are calculated from.</param>
	/// <param name="destination">The destination time series the results are written into.</param>
	/// <param name="triggers">The trigger settings that determine when a result is produced.</param>
	/// <returns>A successful result, or a failure carrying a human-readable message.</returns>
	public static CalculationValidationResult Validate(
		IReadOnlyList<TimeSeries> sources,
		TimeSeries destination,
		CalculationTriggerConfig triggers)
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

		// A flexible destination is always valid. A fixed destination is only allowed when every
		// trigger moment lands on one regular grid (spec §4.1).
		if (destination is FixedTimeSeries fixedDestination)
		{
			var participating = new List<Duration>();

			if (triggers.SourceTriggered)
			{
				// Source records become trigger moments, so every source must be on a fixed grid.
				foreach (var source in sources)
				{
					if (source is not FixedTimeSeries fixedSource)
						return CalculationValidationResult.Failure(
							"A fixed destination requires all sources to be fixed when source triggering is used.");
					participating.Add(fixedSource.Config.Interval);
				}
			}

			if (triggers.TimerInterval != Duration.Zero)
				participating.Add(triggers.TimerInterval);

			if (participating.Count == 0)
				return CalculationValidationResult.Failure(
					"A fixed destination requires grid-aligned triggering (a timer and/or fixed sources).");

			// The finest participating interval; every other must be a whole-number multiple of it.
			var finest = participating[0];
			foreach (var interval in participating)
			{
				if (ApproxTicks(interval) < ApproxTicks(finest))
					finest = interval;
			}
			foreach (var interval in participating)
			{
				if (!interval.IsDivisableBy(finest))
					return CalculationValidationResult.Failure(
						"All participating intervals must be mutually divisible for a fixed destination.");
			}

			if (fixedDestination.Config.Interval != finest)
				return CalculationValidationResult.Failure(
					"The destination interval must equal the finest participating interval.");
		}

		return CalculationValidationResult.Success;
	}

	private static long ApproxTicks(Duration duration) =>
		duration.Ticks + duration.Months * 30 * TimeSpan.TicksPerDay;

	/// <inheritdoc/>
	public override void Initialize()
	{
		lock (locker)
		{
			advancedTo = GetLatestSourceRecordTime();

			var lastRecord = Destination.GetLatest(DateTime.MaxValue, 1).FirstOrDefault(TimeValue.Empty);
			if (lastRecord.IsEmpty)
			{
				BackFill();
			}
			else
			{
				// Resume after a restart: re-evaluate only the latest still-provisional result,
				// then go live. Completed results are kept as-is (spec §3.8).
				var lastTime = lastRecord.Time;   // read methods return UTC times
				lastResultTime = lastTime;
				if (Triggers.TimerInterval != Duration.Zero)
					lastTickTime = Triggers.TimerInterval.Floor(lastTime);
				if (lastRecord.IsProvisional)
					ProduceResult(lastTime, isRecompute: true);
			}

			SubscribeToSources();
			isInitialized = true;
		}
	}

	private void BackFill()
	{
		// Zero-source calculations and calculations without any source data are driven purely by
		// Tick; there is nothing to replay here.
		if (Sources.Count == 0 || advancedTo == DateTime.MinValue)
			return;

		var startPoint = GetStartPoint();
		if (startPoint == DateTime.MaxValue)
			return;   // A source has no data yet; nothing can be produced.

		var horizon = startPoint;
		var lengthFloor = advancedTo - Destination.Config.Length;
		if (lengthFloor > horizon)
			horizon = lengthFloor;

		SetReplayActive(true);
		try
		{
			ReplayWindow(horizon, advancedTo);
		}
		finally
		{
			SetReplayActive(false);
		}
	}

	/// <inheritdoc/>
	/// <remarks>
	/// With a configured timer interval, produces results at each interval-aligned tick from the
	/// last produced one up to <paramref name="currentTime"/>, reconstructing each by
	/// carry-forward. <paramref name="currentTime"/> is floored to the configured interval so
	/// results land on the grid regardless of the exact moment the host calls.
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

			// A pending coalescing burst is evaluated now so its result is ordered before the ticks
			FlushPendingGroup();

			var interval = Triggers.TimerInterval;
			if (interval == Duration.Zero)
				return;

			var alignedNow = interval.Floor(currentTimeUtc);

			// The first tick produces only the current floored grid point; there is no earlier tick
			// to fill from. History back-fill for a calculation with sources happens in Initialize,
			// and a zero-source/no-data calculation has nothing to reconstruct.
			DateTime from = lastTickTime == DateTime.MinValue ? alignedNow : lastTickTime + interval;

			SetReplayActive(true);
			try
			{
				for (var tick = from; tick <= alignedNow; tick += interval)
				{
					ProduceResult(tick, isRecompute: true);
					if (tick > lastResultTime)
						lastResultTime = tick;
					lastTickTime = tick;
				}
			}
			finally
			{
				SetReplayActive(false);
			}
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
			if (Destination is FixedTimeSeries fixedDestination)
			{
				// Match the aggregators (IntervalAggregator.RecalculateCore): recompute whole
				// destination-grid intervals, so the interval that contains fromTime is rewritten
				// too. This keeps the affected range comparable whether the destination is fed by
				// an aggregator or a value calculation.
				fixedDestination.AdaptTimeZone(ref from);
				from = fixedDestination.Config.Interval.Floor(from);
				fixedDestination.AdaptTimeZone(ref from, useUniversalTime: true);
			}
			else
			{
				// A flexible destination has no record grid, so recompute from the exact time.
				Destination.AdaptTimeZone(ref from, useUniversalTime: true);
			}
			var lengthFloor = advancedTo - Destination.Config.Length;
			if (from < lengthFloor)
				from = lengthFloor;

			bool wasSubscribed = IsSubscribed;
			if (wasSubscribed)
				UnsubscribeFromSources();
			SetReplayActive(true);
			try
			{
				RecomputeWindow(from, advancedTo);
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
	public override void Dispose()
	{
		lock (locker)
		{
			if (IsDisposed)
				return;
			FlushPendingGroup();
			UnsubscribeFromSources();
			StopCoalescingTimer();
			MarkDisposed();
		}
		GC.SuppressFinalize(this);
	}

	#region Result production

	/// <inheritdoc/>
	protected override void OnSourceTriggerMoment(DateTime triggerTimeUtc)
	{
		// In-order live trigger: produce a single result. "Nothing" simply writes no record.
		ProduceResult(triggerTimeUtc, isRecompute: false);
	}

	/// <inheritdoc/>
	protected override void ReplayFrom(DateTime fromTimeUtc)
	{
		SetReplayActive(true);
		try
		{
			RecomputeWindow(fromTimeUtc, advancedTo);
		}
		finally
		{
			SetReplayActive(false);
		}
	}

	/// <summary>
	/// Clears the destination records from the cut point forward and replays the trigger timeline
	/// up to <paramref name="toUtc"/>.
	/// </summary>
	private void RecomputeWindow(DateTime fromUtc, DateTime toUtc)
	{
		// Clear every destination record from the cut point forward, not just up to the replay end,
		// so stale records beyond the current source data are removed and only re-created if the
		// replay actually produces them (spec §3.9).
		foreach (var record in Destination.GetRange(fromUtc, DateTime.MaxValue).ToList())
		{
			Destination.AddOrUpdate(TimeValue.EmptyFor(record.Time));
		}
		ReplayWindow(fromUtc, toUtc);
	}

	/// <summary>
	/// Replays the trigger timeline (source-triggered groups and timer ticks) over the window,
	/// producing one result per trigger moment in time order.
	/// </summary>
	private void ReplayWindow(DateTime fromUtc, DateTime toUtc)
	{
		if (toUtc < fromUtc)
			return;

		var tickTimes = ComputeTimerTickTimes(fromUtc, toUtc);

		var triggerTimes = new SortedSet<DateTime>();
		foreach (var time in ComputeSourceTriggerTimes(fromUtc, toUtc))
		{
			triggerTimes.Add(time);
		}
		foreach (var time in tickTimes)
		{
			triggerTimes.Add(time);
		}

		foreach (var time in triggerTimes)
		{
			ProduceResult(time, isRecompute: true);
			if (time > lastResultTime)
				lastResultTime = time;
		}

		if (tickTimes.Count > 0)
			lastTickTime = tickTimes[^1];
	}

	private void ProduceResult(DateTime targetTimeUtc, bool isRecompute)
	{
		BuildSnapshot(targetTimeUtc, out bool anyAbsent, out bool anyMissingRated);

		if (anyAbsent)
		{
			// An input has no value yet at this moment: produce nothing (spec §3.8).
			if (isRecompute)
				Destination.AddOrUpdate(TimeValue.EmptyFor(targetTimeUtc));
			return;
		}
		if (anyMissingRated)
		{
			// Any missing source value makes the whole result missing (spec §3.10).
			Destination.AddOrUpdate(new TimeValue(targetTimeUtc, 0, TimeValueFlags.Missing));
			return;
		}

		if (TryInvokeInstruction(targetTimeUtc, out double value))
		{
			var flags = DeriveResultFlags();
			Destination.AddOrUpdate(new TimeValue(targetTimeUtc, value, flags));
		}
		else if (isRecompute)
		{
			// "Nothing"/failure on a recompute deletes any existing record at this time (spec §3.12, §4.2).
			Destination.AddOrUpdate(TimeValue.EmptyFor(targetTimeUtc));
		}
	}

	#endregion Result production
}
