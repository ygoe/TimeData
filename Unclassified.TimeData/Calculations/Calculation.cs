using System.Collections.ObjectModel;
using Microsoft.Extensions.Logging;
using Unclassified.TimeData.Storage;

namespace Unclassified.TimeData.Calculations;

/// <summary>
/// Base class holding the common multi-source machinery shared by all calculation kinds. A
/// calculation takes zero or more source time series, runs a host-supplied
/// <see cref="CalculationInstruction"/> over their values, and writes the results into a single
/// destination time series.
/// </summary>
/// <remarks>
/// <para>
/// Calculations are a separate, parallel concept to aggregators: they do not share code or a base
/// class with them and are not a kind of aggregator. They do, however, mirror the aggregators'
/// conventions on purpose: the host creates a calculation with the series instances and all options
/// and then calls <see cref="Initialize"/>; the calculation subscribes to its sources' record
/// notifications, participates in the same notification buffering, can re-run over past data via
/// <see cref="Recalculate"/>, and is driven by the host's clock through <see cref="Tick"/>. The
/// only timer it owns is the one that ends the quiet window of a
/// <see cref="CalculationTriggerConfig.CoalescingDelay"/> on the real clock.
/// </para>
/// <para>
/// A calculation is immutable after creation. Because the set of sources is implied by the chosen
/// instruction, any change is made by disposing and recreating the calculation rather than by
/// in-place patching; there are no setters.
/// </para>
/// <para>
/// <b>Thread safety:</b> <see cref="Initialize"/>, <see cref="Tick"/>, <see cref="Recalculate"/> and
/// <see cref="Dispose"/> are safe to call concurrently, as are the source event handlers and the
/// coalescing timer callback; they all serialize on <see cref="locker"/>. Derived calculations must
/// take <see cref="locker"/> for any new public entry point that touches calculation state.
/// </para>
/// </remarks>
public abstract class Calculation : IDisposable
{
	/// <summary>
	/// Synchronizes all state operations of the calculation, including the source event handlers
	/// and the coalescing timer callback.
	/// </summary>
	protected readonly Lock locker = new();

	/// <summary>
	/// The reusable snapshot dictionary handed to the instruction. It is wrapped once in a
	/// read-only view (<see cref="snapshotView"/>) and only re-populated between calls, never
	/// reallocated, so the instruction cannot retain or mutate the library's bookkeeping.
	/// </summary>
	private readonly Dictionary<TimeSeries, TimeValue> snapshotValues;
	private readonly ReadOnlyDictionary<TimeSeries, TimeValue> snapshotView;

	/// <summary>
	/// The set of sources that currently have a buffered batch open. The destination notifications
	/// stay buffered while this is non-empty (see <see cref="UpdateDestinationBuffering"/>).
	/// Tracking the set of sources (keyed by identity) rather than a counter keeps an unmatched
	/// bracket event (possibly missed during Recalculate or fresh subscription) from leaving the
	/// buffering stuck.
	/// </summary>
	private readonly HashSet<TimeSeries> sourcesInBatch = [];

	private bool isSubscribed;
	private bool isReplayActive;
	private bool sourceEdgesConnected;

	private Timer? coalescingTimer;
	private bool pendingGroupActive;
	private DateTime pendingGroupMinTime;
	private DateTime pendingGroupMaxTime;

	/// <summary>
	/// The latest moment in UTC the calculation has advanced to: the maximum of the latest source
	/// record time seen and the latest host-provided <see cref="Tick"/> time. This is the
	/// calculation's notion of "now" and is used instead of the wall clock so the behaviour stays
	/// deterministic.
	/// </summary>
	protected DateTime advancedTo;

	/// <summary>
	/// The UTC time of the latest result the calculation has produced (or evaluated). A source
	/// record arriving with an earlier time is treated as a late, out-of-order correction
	/// (calculation spec §3.7).
	/// </summary>
	protected DateTime lastResultTime = DateTime.MinValue;

	/// <summary>
	/// Indicates whether <see cref="Initialize"/> has completed.
	/// </summary>
	protected bool isInitialized;

	/// <summary>
	/// Initializes a new instance of the <see cref="Calculation"/> class.
	/// </summary>
	/// <param name="sources">The source time series the results are calculated from. May be empty
	///   for a rule that depends only on time.</param>
	/// <param name="destination">The single destination time series the results are written into.</param>
	/// <param name="instruction">The host-supplied rule that turns the source values (and the
	///   target time) into one number, or "nothing".</param>
	/// <param name="triggers">The trigger settings (source triggering, coalescing delay, timer
	///   interval) that determine when a result is produced.</param>
	/// <param name="logger">An optional logger used at warning level to report instruction
	///   failures. When <see langword="null"/>, such failures are silent.</param>
	/// <exception cref="ArgumentNullException"><paramref name="instruction"/>,
	///   <paramref name="sources"/>, <paramref name="destination"/> or <paramref name="triggers"/>
	///   is <see langword="null"/>.</exception>
	protected Calculation(
		IReadOnlyList<TimeSeries> sources,
		TimeSeries destination,
		CalculationInstruction instruction,
		CalculationTriggerConfig triggers,
		ILogger? logger)
	{
		ArgumentNullException.ThrowIfNull(sources);
		ArgumentNullException.ThrowIfNull(destination);
		ArgumentNullException.ThrowIfNull(instruction);
		ArgumentNullException.ThrowIfNull(triggers);

		Sources = sources;
		Destination = destination;
		Instruction = instruction;
		Triggers = triggers;
		Logger = logger;

		snapshotValues = new Dictionary<TimeSeries, TimeValue>(sources.Count);
		snapshotView = new ReadOnlyDictionary<TimeSeries, TimeValue>(snapshotValues);
	}

	/// <summary>
	/// Gets the source time series the results are calculated from. May be empty.
	/// </summary>
	public IReadOnlyList<TimeSeries> Sources { get; }

	/// <summary>
	/// Gets the single destination time series the results are written into.
	/// </summary>
	public TimeSeries Destination { get; }

	/// <summary>
	/// Gets the host-supplied rule that produces a result number, or "nothing".
	/// </summary>
	public CalculationInstruction Instruction { get; }

	/// <summary>
	/// Gets the trigger settings that determine when a result is produced.
	/// </summary>
	public CalculationTriggerConfig Triggers { get; }

	/// <summary>
	/// Gets a host-supplied description used to identify this calculation in log messages. When
	/// unset, the log messages omit it.
	/// </summary>
	public string? Description { get; init; }

	/// <summary>
	/// Gets the optional logger used to report instruction failures. If unset, failures will be
	/// silent.
	/// </summary>
	protected ILogger? Logger { get; }

	/// <summary>
	/// Gets a value indicating whether the calculation has been disposed.
	/// </summary>
	protected bool IsDisposed { get; private set; }

	/// <summary>
	/// Initializes the calculation and subscribes to the source series events to process new
	/// records as they arrive. This must be called once before the calculation goes live. It seeds
	/// the current values from the sources' latest records and performs the start-up back-fill or
	/// resume as appropriate.
	/// </summary>
	public abstract void Initialize();

	/// <summary>
	/// Advances the calculation to <paramref name="currentTime"/> on the host's clock.
	/// Timer-triggered results are produced only here; the host calls this whenever its own
	/// scheduler fires. It also evaluates a pending coalesced group of source records right away.
	/// The exact semantics
	/// depend on the calculation kind (timer-triggered results, or re-evaluating a time-dependent
	/// condition and refreshing the live running value).
	/// </summary>
	/// <param name="currentTime">The current time, supplied by the host so it stays host-controlled
	///   and testable.</param>
	public abstract void Tick(DateTime currentTime);

	/// <summary>
	/// Rewrites past destination data from <paramref name="fromTime"/> onward with the current
	/// instruction. This is the host-invoked repair path, distinct from the automatic out-of-order
	/// handling of normal live processing.
	/// </summary>
	/// <param name="fromTime">The point in time from which to recalculate.</param>
	public abstract void Recalculate(DateTime fromTime);

	/// <summary>
	/// Unsubscribes from the source series events, finishes the calculation state and releases the
	/// resources used by the calculation.
	/// </summary>
	public abstract void Dispose();

	#region Source subscription

	/// <summary>
	/// Registers a dependency edge from every source to the destination, rejecting a wiring that
	/// would make the destination feed back into any source. Derived classes call this at the start
	/// of <see cref="Initialize"/>, before any record is propagated.
	/// </summary>
	/// <remarks>
	/// All-or-nothing: if any source would close a cycle, the edges already added for this
	/// calculation are rolled back before the exception propagates, so a rejected calculation
	/// leaves the graph unchanged and consistent.
	/// </remarks>
	/// <exception cref="CyclicSeriesDependencyException">The wiring would form a dependency cycle.</exception>
	protected void ConnectSourceEdges()
	{
		if (sourceEdgesConnected)
			return;
		int added = 0;
		try
		{
			foreach (var source in Sources)
			{
				source.ConnectDownstream(Destination);
				added++;
			}
		}
		catch
		{
			for (int i = 0; i < added; i++)
			{
				Sources[i].DisconnectDownstream(Destination);
			}
			throw;
		}
		sourceEdgesConnected = true;
	}

	/// <summary>
	/// Removes the dependency edges registered by <see cref="ConnectSourceEdges"/>.
	/// </summary>
	protected void DisconnectSourceEdges()
	{
		if (!sourceEdgesConnected)
			return;
		foreach (var source in Sources)
		{
			source.DisconnectDownstream(Destination);
		}
		sourceEdgesConnected = false;
	}

	/// <summary>
	/// Subscribes to every source's record and buffering events. Must only be called outside of any
	/// source batch (spec §3.11).
	/// </summary>
	protected void SubscribeToSources()
	{
		if (isSubscribed)
			return;
		foreach (var source in Sources)
		{
			source.RecordAdded += OnSourceRecordAdded;
			source.BufferedRecordsStart += OnSourceBufferedRecordsStart;
			source.BufferedRecordsEnd += OnSourceBufferedRecordsEnd;
		}
		isSubscribed = true;
	}

	/// <summary>
	/// Unsubscribes from every source's record and buffering events. Safe to call when not
	/// subscribed.
	/// </summary>
	protected void UnsubscribeFromSources()
	{
		if (!isSubscribed)
			return;
		foreach (var source in Sources)
		{
			source.RecordAdded -= OnSourceRecordAdded;
			source.BufferedRecordsStart -= OnSourceBufferedRecordsStart;
			source.BufferedRecordsEnd -= OnSourceBufferedRecordsEnd;
		}
		sourcesInBatch.Clear();
		UpdateDestinationBuffering();
		isSubscribed = false;
	}

	/// <summary>
	/// Gets a value indicating whether the calculation is currently subscribed to its sources.
	/// </summary>
	protected bool IsSubscribed => isSubscribed;

	private void OnSourceRecordAdded(object? sender, TimeValue record)
	{
		if (sender is not TimeSeries source)
			return;
		lock (locker)
		{
			if (IsDisposed)
				return;
			// The RecordAdded event delivers the record in the source's storage zone (the read
			// methods normalize to UTC, but this notification does not), so adapt it here.
			var recordUtc = record;
			source.AdaptTimeZone(ref recordUtc, useUniversalTime: true);
			ProcessSourceRecord(recordUtc);
		}
	}

	private void OnSourceBufferedRecordsStart(object? sender, EventArgs args)
	{
		if (sender is not TimeSeries source)
			return;
		lock (locker)
		{
			sourcesInBatch.Add(source);
			UpdateDestinationBuffering();
		}
	}

	private void OnSourceBufferedRecordsEnd(object? sender, EventArgs args)
	{
		if (sender is not TimeSeries source)
			return;
		lock (locker)
		{
			sourcesInBatch.Remove(source);
			// A burst across several sources may have left a coalescing group pending whose quiet
			// window has not elapsed in real time yet; flush it now that the batch is complete so
			// the result is part of this buffered flush.
			if (sourcesInBatch.Count == 0)
				FlushPendingGroup();
			UpdateDestinationBuffering();
		}
	}

	#endregion Source subscription

	#region Destination buffering

	/// <summary>
	/// Holds (or releases) the destination's record-added notifications while a back-fill or
	/// <see cref="Recalculate"/> runs, so a whole replay flushes once at the end (spec §3.11).
	/// </summary>
	/// <param name="active">Specifies whether a replay is in progress.</param>
	protected void SetReplayActive(bool active)
	{
		isReplayActive = active;
		UpdateDestinationBuffering();
	}

	private void UpdateDestinationBuffering()
	{
		// Setting the same value is a no-op in the series; turning it off flushes the buffer once.
		Destination.BufferRecordAddedEvent = isReplayActive || sourcesInBatch.Count > 0;
	}

	#endregion Destination buffering

	#region Carry-forward and instruction evaluation

	/// <summary>
	/// Gets a source's value as of a target time by carry-forward (spec §3.3): the most recent
	/// record at or before <paramref name="targetTimeUtc"/>, or <see cref="TimeValue.Empty"/> if
	/// the source has no record yet.
	/// </summary>
	/// <param name="source">The source series to read.</param>
	/// <param name="targetTimeUtc">The target time in UTC.</param>
	/// <returns>The carried-forward record, with its time normalized to UTC.</returns>
	protected static TimeValue GetValueAsOf(TimeSeries source, DateTime targetTimeUtc)
	{
		// Read methods return records with UTC times (TimeSeries read-method contract), so no
		// time-zone adaptation is needed here.
		return source.GetLatest(targetTimeUtc, 1).LastOrDefault(TimeValue.Empty);
	}

	/// <summary>
	/// Reconstructs every source's value as of <paramref name="targetTimeUtc"/> into the reusable
	/// snapshot and reports how the inputs stand.
	/// </summary>
	/// <param name="targetTimeUtc">The target time in UTC.</param>
	/// <param name="anyAbsent">Receives <see langword="true"/> if any source has no record yet as
	///   of the target time (before its first record). Then nothing can be produced (spec §3.8).</param>
	/// <param name="anyMissingRated">Receives <see langword="true"/> if any present source value is
	///   rated <see cref="TimeValueFlags.Missing"/>. Then the result is missing (spec §3.10).</param>
	/// <remarks>
	/// The reconstructed snapshot is the calculation's current evaluation state. It is a reused
	/// buffer, valid only until the next <see cref="BuildSnapshot"/> call.
	/// </remarks>
	protected void BuildSnapshot(DateTime targetTimeUtc, out bool anyAbsent, out bool anyMissingRated)
	{
		anyAbsent = false;
		anyMissingRated = false;
		foreach (var source in Sources)
		{
			var value = GetValueAsOf(source, targetTimeUtc);
			snapshotValues[source] = value;
			if (value.IsEmpty)
				anyAbsent = true;
			else if (value.IsMissing)
				anyMissingRated = true;
		}
	}

	/// <summary>
	/// Runs the instruction over the already-built snapshot (see <see cref="BuildSnapshot"/>) and
	/// reports a single usable result number. Returns <see langword="false"/> ("nothing") when the
	/// instruction throws, returns "nothing", not-a-number or infinity (spec §3.12). Such failures
	/// are reported through <see cref="Logger"/> at warning level and never escape. The caller must
	/// have ensured no source is absent or missing before calling.
	/// </summary>
	/// <param name="targetTimeUtc">The target time in UTC.</param>
	/// <param name="value">Receives the result value on success.</param>
	/// <returns><see langword="true"/> if a usable result was produced; otherwise,
	///   <see langword="false"/>.</returns>
	protected bool TryInvokeInstruction(DateTime targetTimeUtc, out double value)
	{
		value = 0;
		double? result;
		try
		{
			result = Instruction(targetTimeUtc, snapshotView);
		}
		catch (Exception ex)
		{
			Logger?.LogWarning(ex, "Calculation \"{Description}\" instruction threw an exception at {TargetTime}.", Description, targetTimeUtc);
			return false;
		}

		if (result is null)
			return false;
		if (double.IsNaN(result.Value) || double.IsInfinity(result.Value))
		{
			Logger?.LogWarning("Calculation \"{Description}\" instruction returned an invalid value ({Value}) at {TargetTime}.", Description, result.Value, targetTimeUtc);
			return false;
		}

		value = result.Value;
		return true;
	}

	/// <summary>
	/// Builds the snapshot and runs the instruction, treating any absent or missing source as
	/// "nothing" (the instruction is not called, spec §3.10). Returns <see langword="false"/> when
	/// any source value is unusable or the instruction yields no usable number (spec §3.12).
	/// </summary>
	/// <param name="targetTimeUtc">The target time in UTC.</param>
	/// <param name="value">Receives the result value on success.</param>
	/// <returns><see langword="true"/> if a usable result was produced; otherwise,
	///   <see langword="false"/>.</returns>
	protected bool TryEvaluate(DateTime targetTimeUtc, out double value)
	{
		value = 0;
		BuildSnapshot(targetTimeUtc, out bool anyAbsent, out bool anyMissingRated);
		if (anyAbsent || anyMissingRated)
			return false;
		return TryInvokeInstruction(targetTimeUtc, out value);
	}

	/// <summary>
	/// Derives the result's quality flags from the source values currently held in the snapshot,
	/// using the aggregators' propagation rules (spec §3.10): the worst rating wins (good &lt;
	/// warning &lt; error) and implausible/incomplete/provisional are combined in. Call right after
	/// a successful <see cref="TryEvaluate"/>, while the snapshot is still valid; missing values
	/// are handled before this point so they do not appear here.
	/// </summary>
	/// <returns>The combined result flags.</returns>
	protected TimeValueFlags DeriveResultFlags()
	{
		var flags = TimeValueFlags.Unrated;
		foreach (var source in Sources)
		{
			CombineFlags(ref flags, snapshotValues[source].Flags);
		}
		return flags;
	}

	private static void CombineFlags(ref TimeValueFlags accumulated, TimeValueFlags add)
	{
		var rating = accumulated & TimeValueFlags.RatingMask;
		var addRating = add & TimeValueFlags.RatingMask;
		// A higher non-missing rating wins (good < warning < error). Missing does not occur here.
		if (addRating != TimeValueFlags.Missing && addRating > rating)
			rating = addRating;

		var combined = accumulated | add;
		var result = rating;
		if (combined.HasFlag(TimeValueFlags.Implausible)) result |= TimeValueFlags.Implausible;
		if (combined.HasFlag(TimeValueFlags.Incomplete)) result |= TimeValueFlags.Incomplete;
		if (combined.HasFlag(TimeValueFlags.Provisional)) result |= TimeValueFlags.Provisional;
		accumulated = result;
	}

	/// <summary>
	/// The three states of the duration calculation's condition (spec §6.2).
	/// </summary>
	protected enum ConditionState
	{
		/// <summary>A source is missing or the instruction returned "nothing" or failed.</summary>
		Unknown,
		/// <summary>The instruction returned zero.</summary>
		False,
		/// <summary>The instruction returned a non-zero finite number.</summary>
		True
	}

	/// <summary>
	/// Evaluates the instruction as of a target time and reads its result as a three-state
	/// condition (spec §6.2): non-zero finite is <see cref="ConditionState.True"/>, zero is
	/// <see cref="ConditionState.False"/>, and a missing source or failed/"nothing" instruction is
	/// <see cref="ConditionState.Unknown"/>.
	/// </summary>
	/// <param name="targetTimeUtc">The target time in UTC.</param>
	/// <returns>The evaluated condition state.</returns>
	protected ConditionState EvaluateCondition(DateTime targetTimeUtc)
	{
		if (TryEvaluate(targetTimeUtc, out double value))
			return value != 0 ? ConditionState.True : ConditionState.False;
		return ConditionState.Unknown;
	}

	#endregion Carry-forward and instruction evaluation

	#region Time anchors

	/// <summary>
	/// Gets the latest record time across all sources, in UTC, or <see cref="DateTime.MinValue"/>
	/// if no source has any record. This is the data-derived "now" used to seed
	/// <see cref="advancedTo"/>.
	/// </summary>
	protected DateTime GetLatestSourceRecordTime()
	{
		var latest = DateTime.MinValue;
		foreach (var source in Sources)
		{
			var record = source.GetLatest(DateTime.MaxValue, 1).LastOrDefault(TimeValue.Empty);
			if (!record.IsEmpty && record.Time > latest)
				latest = record.Time;
		}
		return latest;
	}

	/// <summary>
	/// Gets the start point (spec §3.8): the earliest time at which every source already has a
	/// value, i.e. the latest of all sources' first-record times, in UTC. Returns
	/// <see cref="DateTime.MinValue"/> for a zero-source calculation (no constraint), or
	/// <see cref="DateTime.MaxValue"/> if any source has no record yet (nothing can be produced).
	/// </summary>
	protected DateTime GetStartPoint()
	{
		if (Sources.Count == 0)
			return DateTime.MinValue;

		var startPoint = DateTime.MinValue;
		foreach (var source in Sources)
		{
			var record = source.GetFirst(DateTime.MinValue, 1).FirstOrDefault(TimeValue.Empty);
			if (record.IsEmpty)
				return DateTime.MaxValue;
			if (record.Time > startPoint)
				startPoint = record.Time;
		}
		return startPoint;
	}

	#endregion Time anchors

	#region Source-triggering and coalescing

	/// <summary>
	/// Handles a normalized (UTC) source record under the lock: advances the time anchor, routes a
	/// late record to the out-of-order replay, and otherwise applies source triggering with the
	/// coalescing delay.
	/// </summary>
	private void ProcessSourceRecord(TimeValue recordUtc)
	{
		if (recordUtc.Time > advancedTo)
			advancedTo = recordUtc.Time;

		if (recordUtc.Time < lastResultTime)
		{
			// Out-of-order, late correction (spec §3.7): recompute from this time forward,
			// reproducing the result as if everything had arrived in order
			var fromTime = recordUtc.Time;
			if (pendingGroupActive && pendingGroupMinTime < fromTime)
				fromTime = pendingGroupMinTime;
			DiscardPendingGroup();
			ReplayFrom(fromTime);
			return;
		}

		if (!Triggers.SourceTriggered)
			return;

		if (Triggers.CoalescingDelay <= TimeSpan.Zero)
		{
			TriggerAt(recordUtc.Time);
		}
		else
		{
			FoldIntoPendingGroup(recordUtc.Time);
		}
	}

	private void FoldIntoPendingGroup(DateTime recordedTimeUtc)
	{
		var delay = Triggers.CoalescingDelay;
		if (pendingGroupActive)
		{
			// Combine only when the recorded times are within the delay of each other; a backlog
			// whose records span more than the delay splits into separate groups (one result each,
			// spec §3.4)
			bool withinWindow =
				recordedTimeUtc - pendingGroupMaxTime <= delay &&
				pendingGroupMinTime - recordedTimeUtc <= delay;
			if (withinWindow)
			{
				if (recordedTimeUtc > pendingGroupMaxTime)
					pendingGroupMaxTime = recordedTimeUtc;
				if (recordedTimeUtc < pendingGroupMinTime)
					pendingGroupMinTime = recordedTimeUtc;
			}
			else
			{
				FlushPendingGroup();
				pendingGroupActive = true;
				pendingGroupMinTime = pendingGroupMaxTime = recordedTimeUtc;
			}
		}
		else
		{
			pendingGroupActive = true;
			pendingGroupMinTime = pendingGroupMaxTime = recordedTimeUtc;
		}

		// Restart the real-time quiet countdown: a true debounce restarts on every record (spec §3.4)
		coalescingTimer ??= new Timer(OnCoalescingTimer, null, Timeout.Infinite, Timeout.Infinite);
		coalescingTimer.Change(delay, Timeout.InfiniteTimeSpan);
	}

	private void OnCoalescingTimer(object? state)
	{
		lock (locker)
		{
			if (IsDisposed)
				return;
			FlushPendingGroup();
		}
	}

	/// <summary>
	/// Produces the result for the currently pending coalescing group, if any, stamped at the
	/// group's latest recorded time (spec §3.5). Used by the real-time timer and synchronously by
	/// <see cref="Tick"/>, <see cref="Recalculate"/> and <see cref="Dispose"/> so a pending burst
	/// is never lost on teardown. Must be called under the lock.
	/// </summary>
	protected void FlushPendingGroup()
	{
		if (!pendingGroupActive)
			return;
		var triggerTime = pendingGroupMaxTime;
		DiscardPendingGroup();
		TriggerAt(triggerTime);
	}

	private void DiscardPendingGroup()
	{
		pendingGroupActive = false;
		coalescingTimer?.Change(Timeout.Infinite, Timeout.Infinite);
	}

	private void TriggerAt(DateTime triggerTimeUtc)
	{
		OnSourceTriggerMoment(triggerTimeUtc);
		if (triggerTimeUtc > lastResultTime)
			lastResultTime = triggerTimeUtc;
	}

	/// <summary>
	/// Produces a result for one source-triggered moment (in-order live processing). The
	/// implementation reconstructs the inputs as of <paramref name="triggerTimeUtc"/> and writes
	/// (or, for the duration kind, steps the episode state machine).
	/// </summary>
	/// <param name="triggerTimeUtc">The trigger moment in UTC.</param>
	protected abstract void OnSourceTriggerMoment(DateTime triggerTimeUtc);

	/// <summary>
	/// Recomputes the destination from <paramref name="fromTimeUtc"/> up to
	/// <see cref="advancedTo"/>, replaying the trigger timeline with the current instruction. Used
	/// for automatic out-of-order correction (spec §3.7); <see cref="Recalculate"/> uses the same
	/// engine after clearing the affected destination records.
	/// </summary>
	/// <param name="fromTimeUtc">The earliest affected time in UTC.</param>
	protected abstract void ReplayFrom(DateTime fromTimeUtc);

	/// <summary>
	/// Computes the source-triggered moments in the window (inclusive), grouping records whose
	/// recorded times are within the coalescing delay of each other into one moment at the group's
	/// latest time (spec §3.4). Returns an empty list when source triggering is off. This is the
	/// same timestamp-based debounce the live path uses, so replay and live processing agree.
	/// </summary>
	/// <param name="fromUtc">The start of the window in UTC.</param>
	/// <param name="toUtc">The end of the window in UTC (inclusive).</param>
	protected List<DateTime> ComputeSourceTriggerTimes(DateTime fromUtc, DateTime toUtc)
	{
		if (!Triggers.SourceTriggered)
			return [];

		var times = new SortedSet<DateTime>();
		foreach (var source in Sources)
		{
			foreach (var record in source.GetRange(fromUtc, toUtc))
			{
				times.Add(record.Time);
			}
		}

		var delay = Triggers.CoalescingDelay;
		if (delay <= TimeSpan.Zero)
			return [.. times];

		var result = new List<DateTime>();
		bool inGroup = false;
		DateTime groupMax = default;
		foreach (var time in times)
		{
			if (!inGroup)
			{
				inGroup = true;
				groupMax = time;
			}
			else if (time - groupMax <= delay)
			{
				groupMax = time;
			}
			else
			{
				result.Add(groupMax);
				groupMax = time;
			}
		}
		if (inGroup)
			result.Add(groupMax);
		return result;
	}

	/// <summary>
	/// Computes the timer trigger times in the window (inclusive), on an absolute grid shifted by
	/// <see cref="CalculationTriggerConfig.TimerDelay"/>. Each returned time is an evaluation time
	/// <c>E = G + delay</c> for an aligned grid point <c>G</c>; the aligned grid point itself is
	/// <c>E - delay</c>. The delay also gates emission: a grid point appears only once its
	/// evaluation time falls within the window. Returns an empty list when no timer interval is
	/// configured.
	/// </summary>
	/// <param name="fromUtc">The start of the window in UTC.</param>
	/// <param name="toUtc">The end of the window in UTC (inclusive).</param>
	protected List<DateTime> ComputeTimerTickTimes(DateTime fromUtc, DateTime toUtc)
	{
		var interval = Triggers.TimerInterval;
		if (interval == Duration.Zero)
			return [];

		var delay = Triggers.TimerDelay;
		var result = new List<DateTime>();
		for (var tick = interval.Ceiling(fromUtc - delay) + delay; tick <= toUtc; tick += interval)
		{
			result.Add(tick);
		}
		return result;
	}

	#endregion Source-triggering and coalescing

	#region Disposal helpers

	/// <summary>
	/// Stops and disposes the owned coalescing timer. Call after the final
	/// <see cref="FlushPendingGroup"/> during disposal.
	/// </summary>
	protected void StopCoalescingTimer()
	{
		coalescingTimer?.Change(Timeout.Infinite, Timeout.Infinite);
		coalescingTimer?.Dispose();
		coalescingTimer = null;
	}

	/// <summary>
	/// Marks the calculation as disposed. After this, source events and the coalescing timer
	/// callback become no-ops.
	/// </summary>
	protected void MarkDisposed() => IsDisposed = true;

	#endregion Disposal helpers
}
