using Microsoft.Extensions.Logging;
using Unclassified.TimeData.Storage;

namespace Unclassified.TimeData.Calculations;

/// <summary>
/// A calculation that produces a new value for each result moment: it uses every source's value as
/// of the target time, calls the instruction, and writes the returned number. If a source has no
/// record yet at that time or the instruction returns "nothing", no record is written; on a
/// recompute an existing record at that time is deleted.
/// </summary>
/// <remarks>
/// <para>
/// If a source value is rated <see cref="TimeValueFlags.Missing"/>, the instruction is not called
/// and a Missing-rated record is written instead. Of consecutive missing results only the first is
/// written, because a reader carries it forward until the next record anyway.
/// </para>
/// <para>
/// A <see cref="FlexibleTimeSeries"/> is always a valid destination. A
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
	/// Indicates whether the most recently produced result was Missing, so the rest of a missing run
	/// is not written again (spec §4.2). Must be seeded from the result preceding any replay.
	/// </summary>
	private bool lastResultWasMissing;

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

			// Every other interval must be a whole-number multiple of the finest participating interval
			var finest = participating.MinBy(interval => interval.ApproxTicks);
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

	/// <inheritdoc/>
	public override void Initialize()
	{
		lock (locker)
		{
			// Reject a cyclic wiring before the back-fill below propagates the first record
			ConnectSourceEdges();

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
				// A missing run started before the restart continues across it, so its remaining
				// moments stay unwritten instead of restarting the run at the first tick
				lastResultWasMissing = lastRecord.IsMissing;
				if (Triggers.TimerInterval != Duration.Zero)
				{
					// Recover the last timer trigger time E = G + delay from the stored stamp: on a
					// fixed destination the stamp is the aligned grid point G, on a flexible one it
					// is E itself (and Floor(E) == G because the delay is shorter than the interval).
					lastTickTime = Triggers.TimerInterval.Floor(lastTime) + Triggers.TimerDelay;
				}
				if (lastRecord.IsProvisional)
					ProduceResult(lastTime, lastTime, isRecompute: true);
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

			var delay = Triggers.TimerDelay;
			// The most recent timer trigger time due by now is the aligned grid point plus the
			// delay. A grid point only becomes due once currentTime reaches G + delay, so subtract
			// the delay before flooring and add it back.
			var alignedNow = interval.Floor(currentTimeUtc - delay) + delay;

			// The first tick produces only the current shifted grid point; there is no earlier tick
			// to fill from. History back-fill for a calculation with sources happens in Initialize,
			// and a zero-source/no-data calculation has nothing to reconstruct.
			DateTime from = lastTickTime == DateTime.MinValue ? alignedNow : lastTickTime + interval;

			// A catch-up range is limited to the window where a result is possible at all, the same
			// rule the Initialize back-fill applies. A range whose sources hold no data would
			// otherwise be walked one interval at a time on every start-up.
			if (from < alignedNow && !ClampToStartPoint(ref from, interval, delay, alignedNow))
				return;

			// A catch-up range holding no source record reconstructs the same snapshot at every tick,
			// so a missing input makes every result in it identical and the range collapses to one.
			if (from < alignedNow && TryCollapseMissingRange(from, alignedNow))
			{
				lastTickTime = alignedNow;
				return;
			}

			SetReplayActive(true);
			try
			{
				for (var tick = from; tick <= alignedNow; tick += interval)
				{
					var stamp = StampTimeFor(tick);
					ProduceResult(tick, stamp, isRecompute: true);
					if (stamp > lastResultTime)
						lastResultTime = stamp;
					lastTickTime = tick;
				}
			}
			finally
			{
				SetReplayActive(false);
			}
		}
	}

	/// <summary>
	/// Produces the single result standing for a whole catch-up range, when the range cannot vary
	/// from tick to tick.
	/// </summary>
	/// <returns><see langword="true"/> if the range was collapsed and the caller must not walk it;
	///   otherwise, <see langword="false"/>.</returns>
	/// <remarks>
	/// A range without any source record in it carries the same snapshot into every tick. That alone
	/// does not make the results identical, because the instruction also sees the target time and may
	/// depend on it. But with a missing input the instruction is never called (spec §3.10), so every
	/// tick would write the same Missing record: the run is written once instead (spec §4.2). This
	/// keeps a restart after a long quiet period independent of how far back the last result lies.
	/// </remarks>
	private bool TryCollapseMissingRange(DateTime fromUtc, DateTime toUtc)
	{
		foreach (var source in Sources)
		{
			var next = source.GetFirst(fromUtc, 1).FirstOrDefault(TimeValue.Empty);
			if (!next.IsEmpty && next.Time <= toUtc)
				return false;   // a record inside the range changes the snapshot partway through
		}

		BuildSnapshot(fromUtc, out bool anyAbsent, out bool anyMissingRated);
		if (anyAbsent || !anyMissingRated)
			return false;

		// Stamped at the last tick of the range, so the record also marks how far the grid has
		// advanced for the next restart
		var stamp = StampTimeFor(toUtc);
		ProduceResult(toUtc, stamp, isRecompute: true);
		if (stamp > lastResultTime)
			lastResultTime = stamp;
		return true;
	}

	/// <summary>
	/// Narrows a timer catch-up range to the part where every source already has a value.
	/// </summary>
	/// <returns><see langword="true"/> if the range can still produce a result; otherwise,
	///   <see langword="false"/>.</returns>
	/// <remarks>
	/// The start point (spec §3.8) is the earliest moment at which all sources have a value, so no
	/// tick before it can produce anything. When the whole range is unreachable, the tick grid is
	/// advanced to <paramref name="alignedNow"/> so the skipped range is not examined again on the
	/// next tick.
	/// </remarks>
	private bool ClampToStartPoint(
		ref DateTime from, Duration interval, TimeSpan delay, DateTime alignedNow)
	{
		var startPoint = GetStartPoint();
		if (startPoint == DateTime.MaxValue)
		{
			// A source has no data at all, so no tick in the range can produce a result
			if (alignedNow > lastTickTime)
				lastTickTime = alignedNow;
			return false;
		}
		// A calculation without sources has no start point, and subtracting the delay from
		// DateTime.MinValue below would not be representable
		if (startPoint == DateTime.MinValue)
			return true;

		// The first tick whose evaluation time is at or after the start point, mirroring the grid
		// that ComputeTimerTickTimes walks
		var firstProducible = interval.Ceiling(startPoint - delay) + delay;
		if (firstProducible > from)
			from = firstProducible;
		return true;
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
			DisconnectSourceEdges();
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
		ProduceResult(triggerTimeUtc, triggerTimeUtc, isRecompute: false);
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
		// Continue the missing run from the last result surviving before the cut point, so the replay
		// writes a Missing record exactly where a run starts. The records from the cut point onward
		// are already deleted, so this reads the one preceding them.
		lastResultWasMissing = Destination.GetLatest(fromUtc, 1).LastOrDefault(TimeValue.Empty).IsMissing;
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

		// Each trigger carries its evaluation time and its stamp (result) time. For a source
		// trigger the two coincide; a timer tick evaluates at the shifted time E but, on a fixed
		// destination, stamps on the aligned grid point E - delay. Ordering by stamp keeps the
		// destination timeline (and lastResultTime) monotonic; identical (eval, stamp) pairs are
		// merged.
		var triggers = new HashSet<(DateTime Eval, DateTime Stamp)>();
		foreach (var time in ComputeSourceTriggerTimes(fromUtc, toUtc))
		{
			triggers.Add((time, time));
		}
		foreach (var eval in tickTimes)
		{
			triggers.Add((eval, StampTimeFor(eval)));
		}

		foreach (var (eval, stamp) in triggers.OrderBy(t => t.Stamp).ThenBy(t => t.Eval))
		{
			ProduceResult(eval, stamp, isRecompute: true);
			if (stamp > lastResultTime)
				lastResultTime = stamp;
		}

		if (tickTimes.Count > 0)
			lastTickTime = tickTimes[^1];
	}

	/// <summary>
	/// Maps a timer trigger (evaluation) time <c>E</c> to the time the result is stamped at. On a
	/// fixed destination the stamp is the aligned grid point <c>E - delay</c> (a fixed series
	/// rejects off-grid record times); on a flexible destination the whole result grid shifts, so
	/// the stamp is <c>E</c> itself.
	/// </summary>
	private DateTime StampTimeFor(DateTime evalTimeUtc) =>
		Destination is FixedTimeSeries ?
			evalTimeUtc - Triggers.TimerDelay :
			evalTimeUtc;

	private void ProduceResult(DateTime evalTimeUtc, DateTime stampTimeUtc, bool isRecompute)
	{
		BuildSnapshot(evalTimeUtc, out bool anyAbsent, out bool anyMissingRated);

		if (anyAbsent)
		{
			// An input has no value yet at this moment: produce nothing (spec §3.8).
			lastResultWasMissing = false;
			if (isRecompute)
				DeleteResultAt(stampTimeUtc);
			return;
		}
		if (anyMissingRated)
		{
			// Any missing source value makes the whole result missing (spec §3.10). Only the first
			// moment of a missing run is written (spec §4.2): the rest repeat it unchanged, and a run
			// lasts until a source delivers again, which can be days of ticks.
			if (!lastResultWasMissing)
				Destination.AddOrUpdate(new TimeValue(stampTimeUtc, 0, TimeValueFlags.Missing));
			lastResultWasMissing = true;
			return;
		}

		lastResultWasMissing = false;
		if (TryInvokeInstruction(evalTimeUtc, out double value))
		{
			var flags = DeriveResultFlags();
			Destination.AddOrUpdate(new TimeValue(stampTimeUtc, value, flags));
		}
		else if (isRecompute)
		{
			// "Nothing"/failure on a recompute deletes any existing record at this time (spec §3.12, §4.2).
			DeleteResultAt(stampTimeUtc);
		}
	}

	/// <summary>
	/// Deletes the destination record at the given time, if there is one.
	/// </summary>
	/// <remarks>
	/// On a flexible destination a delete is an append, so a tombstone written where no record
	/// exists grows the file without changing what any read returns.
	/// </remarks>
	private void DeleteResultAt(DateTime stampTimeUtc)
	{
		if (!Destination.Get(stampTimeUtc).IsEmpty)
			Destination.AddOrUpdate(TimeValue.EmptyFor(stampTimeUtc));
	}

	#endregion Result production
}
