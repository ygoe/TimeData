using Unclassified.TimeData.Storage;

namespace Unclassified.TimeData.Aggregations;

/// <summary>
/// Base class for aggregators that calculate a moving (sliding-window) statistic over a trailing
/// time window of a fixed-grid source series. Unlike <see cref="IntervalAggregator"/>, whose
/// windows are fixed, aligned and non-overlapping, a moving aggregator recomputes the statistic
/// over the last <c>N = window / sourceInterval</c> source slots on each <see cref="Tick"/>, where
/// the window slides with the current time. Because the source is a <see cref="FixedTimeSeries"/>
/// (equal-duration slots), the statistic is a simple reducer over those slots with no per-window
/// time-weighting.
/// </summary>
/// <remarks>
/// <para>
/// The result is <b>end-stamped</b>: a record at time <c>T</c> covers the window
/// <c>(T - window, T]</c>, unlike the start-stamped interval series. Nothing reads a moving series
/// as a downsampling source, so this is a safe leaf-only convention.
/// </para>
/// <para>
/// <see cref="Tick"/> is the primary driver; it recomputes the current destination slot (and
/// finalizes any elapsed ones) from the source on demand. Aggregators that include the still-open
/// provisional source slot (see <see cref="IncludeProvisionalSlot"/>) additionally subscribe to the
/// source's record events for sub-tick responsiveness.
/// </para>
/// </remarks>
public abstract class MovingAggregator : Aggregator
{
	private readonly Duration window;
	private readonly Duration sourceInterval;
	private readonly Duration destInterval;
	private DateTime lastRecordTime;

	/// <summary>
	/// Initializes a new instance of the <see cref="MovingAggregator"/> class.
	/// </summary>
	/// <param name="source">The fixed-grid source series the statistic is calculated from. Its
	///   interval must evenly divide <paramref name="window"/>.</param>
	/// <param name="destination">The destination series the moving values are written to. Its
	///   interval must equal the source interval.</param>
	/// <param name="window">The length of the trailing window.</param>
	/// <exception cref="ArgumentException">The destination interval differs from the source
	///   interval, or the window is not an integer multiple of the source interval.</exception>
	/// <remarks>
	/// A destination on a different grid is rejected because each result is computed for the
	/// destination grid point at or before the current time, so a coarser grid would leave out the
	/// source slots after its last grid point, and a finer one would only repeat records. A coarser
	/// moving series is built over a coarser source series instead.
	/// </remarks>
	protected MovingAggregator(FixedTimeSeries source, FixedTimeSeries destination, Duration window)
		: base(source, destination)
	{
		this.window = window;
		sourceInterval = source.Config.Interval;
		destInterval = destination.Config.Interval;

		if (destInterval != sourceInterval)
			throw new ArgumentException($"The destination interval ({destInterval}) must equal the source interval ({sourceInterval}).", nameof(destination));
		if (!window.IsDivisableBy(sourceInterval))
			throw new ArgumentException($"The window ({window}) must be an integer multiple of the source interval ({sourceInterval}).", nameof(window));
	}

	/// <summary>
	/// Gets the trailing window length covered by each result.
	/// </summary>
	public Duration Window => window;

	/// <summary>
	/// Gets a value indicating whether the still-open current source slot is included in the
	/// window. Magnitude statistics (average, sum) exclude it because its partial coverage distorts
	/// the result; idempotent statistics (minimum, maximum) include it for a faster response and
	/// accept the slightly wider effective window.
	/// </summary>
	protected abstract bool IncludeProvisionalSlot { get; }

	/// <summary>
	/// Gets a value indicating whether non-missing source ratings (Good/Warning/Error) are
	/// propagated into the result. Value statistics propagate them; count-like or pure-sum
	/// statistics ignore them (see <see cref="Aggregator.UpdateFlags"/>).
	/// </summary>
	protected virtual bool PropagateRatings => true;

	/// <summary>
	/// Reduces the non-missing source slots of the current window to a result value, and optionally
	/// a minimum/maximum range.
	/// </summary>
	/// <param name="slots">The non-missing source slots in the window, in ascending time order.
	///   Never empty.</param>
	/// <param name="value">The result value.</param>
	/// <param name="minValue">The result minimum, when <paramref name="hasMinMax"/> is set.</param>
	/// <param name="maxValue">The result maximum, when <paramref name="hasMinMax"/> is set.</param>
	/// <param name="hasMinMax">Whether the result carries a distinct min/max range.</param>
	/// <returns><see langword="true"/> if a record should be written; otherwise,
	///   <see langword="false"/>.</returns>
	protected abstract bool TryReduce(IReadOnlyList<TimeValue> slots, out double value, out double minValue, out double maxValue, out bool hasMinMax);

	/// <inheritdoc/>
	public override void Initialize()
	{
		lock (locker)
		{
			// Reject a cyclic wiring before this aggregator can propagate any record
			ConnectSourceEdge();

			// Only stats that react to the provisional slot need live source events; others are
			// recomputed entirely on each Tick.
			if (IncludeProvisionalSlot)
				SubscribeToSource();
			isInitialized = true;
		}
	}

	/// <summary>
	/// Recomputes the destination slot for the current time and finalizes any slots that elapsed
	/// since the previous call. Call this regularly (e.g. on the same timer that drives the source
	/// aggregators' <see cref="IntervalAggregator.FinishInterval"/>), after the source series have
	/// been finalized for the cycle.
	/// </summary>
	/// <param name="currentTime">The current time.</param>
	public void Tick(DateTime currentTime)
	{
		lock (locker)
		{
			var recordTime = AlignToDestGrid(currentTime);
			if (recordTime == default)
				return;

			var start = lastRecordTime != default && lastRecordTime <= recordTime ? lastRecordTime : recordTime;

			if (!destinationBufferedOverride)
				destination.BufferRecordAddedEvent = true;
			try
			{
				for (var t = start; t <= recordTime; t += destInterval)
				{
					ComputeAndWrite(t);
				}
			}
			finally
			{
				if (!destinationBufferedOverride)
					destination.BufferRecordAddedEvent = false;
			}
			lastRecordTime = recordTime;
		}
	}

	/// <inheritdoc/>
	protected override void OnSourceRecord(TimeValue record)
	{
		// Reached only when subscribed (IncludeProvisionalSlot): recompute the destination slot
		// that the new (or updated) source record affects, for sub-tick responsiveness.
		lock (locker)
		{
			var recordTime = AlignToDestGrid(record.Time);
			if (recordTime == default)
				return;

			if (!destinationBufferedOverride)
				destination.BufferRecordAddedEvent = true;
			try
			{
				ComputeAndWrite(recordTime);
			}
			finally
			{
				if (!destinationBufferedOverride)
					destination.BufferRecordAddedEvent = false;
			}
		}
	}

	/// <inheritdoc/>
	/// <remarks>
	/// Records are recomputed up to the latest source record. A source change at time <c>t</c>
	/// affects results up to <c>t + window</c>, so pass the earliest changed source time as
	/// <paramref name="fromTime"/>.
	/// </remarks>
	protected override void RecalculateCore(DateTime fromTime)
	{
		lock (locker)
		{
			var fromTimeAligned = AlignToDestGrid(fromTime);
			var latest = source.GetLatest(DateTime.MaxValue, 1).FirstOrDefault(TimeValue.Empty);
			if (latest.IsEmpty)
				return;
			var toAligned = AlignToDestGrid(latest.Time);
			if (toAligned < fromTimeAligned)
				return;

			destinationBufferedOverride = true;
			destination.BufferRecordAddedEvent = true;
			try
			{
				// Clear existing records from fromTime onward, then recompute the covered range
				foreach (var record in destination.GetRange(fromTimeAligned, DateTime.MaxValue).ToList())
				{
					destination.AddOrUpdate(TimeValue.EmptyFor(record.Time));
				}
				for (var t = fromTimeAligned; t <= toAligned; t += destInterval)
				{
					ComputeAndWrite(t);
				}
			}
			finally
			{
				destinationBufferedOverride = false;
				destination.BufferRecordAddedEvent = false;
			}
			lastRecordTime = toAligned;
		}
	}

	private void ComputeAndWrite(DateTime recordTime)
	{
		// In universal time, because the source reads a local time in its own time zone
		var windowStartUtc = recordTime - window;
		destination.AdaptTimeZone(ref windowStartUtc, useUniversalTime: true);
		var windowEndUtc = IncludeProvisionalSlot ? recordTime : recordTime - sourceInterval;
		destination.AdaptTimeZone(ref windowEndUtc, useUniversalTime: true);
		var slots = source.GetRange(windowStartUtc, windowEndUtc).ToList();

		var usable = slots.Where(s => !s.IsMissing).ToList();
		if (usable.Count == 0)
			return;

		if (!TryReduce(usable, out double value, out double minValue, out double maxValue, out bool hasMinMax))
			return;

		// A window with no usable data at all produces no record (handled by the early return
		// above), so the flags here always reflect at least one non-missing slot; a missing slot
		// only OR-s in Incomplete.
		TimeValueFlags flags = default;
		foreach (var slot in slots)
		{
			UpdateFlags(ref flags, slot.Flags, PropagateRatings);
		}

		// Provisional while the window is not yet fully backed by source data (cold start) or it
		// still includes a provisional source slot (the OR-in happens via UpdateFlags above)
		var earliest = source.GetFirst(DateTime.MinValue, 1).FirstOrDefault(TimeValue.Empty);
		bool windowFull = !earliest.IsEmpty && earliest.Time <= windowStartUtc;
		if (!windowFull && flags != TimeValueFlags.Missing)
			flags |= TimeValueFlags.Provisional;

		var newRecord = hasMinMax ?
			new TimeValue(recordTime, value, minValue, maxValue, flags) :
			new TimeValue(recordTime, value, flags);
		destination.AddOrUpdate(newRecord);
	}

	private DateTime AlignToDestGrid(DateTime time)
	{
		destination.AdaptTimeZone(ref time);
		return destInterval.Floor(time);
	}
}
