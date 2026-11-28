using Unclassified.TimeData.Storage;

namespace Unclassified.TimeData.Aggregations;

/// <summary>
/// Implements an aggregator that takes the first value of each interval of the destination series,
/// i.e. the value that was valid at the start of the interval.
/// </summary>
/// <remarks>
/// <para>
/// This aggregator considers the last record of the previous interval as still valid from the
/// beginning of the current interval (carry-forward), unless there is a record directly at the
/// interval start time. That carried-forward or interval-start record provides the first value
/// (with minimum/maximum range and flags), which does not change for the rest of the interval.
/// </para>
/// <para>
/// Missing-rated records are skipped when choosing the value. While an interval has so far produced
/// only a missing record and is not finished yet, that record is marked
/// <see cref="TimeValueFlags.Provisional"/> because a later non-missing record would become the
/// first value and replace it. If all source records in the interval are
/// <see cref="TimeValueFlags.Missing"/> (and also the previous interval's last record, if
/// considered), the resulting record is also marked as <see cref="TimeValueFlags.Missing"/> to
/// preserve that mark.
/// </para>
/// </remarks>
public class FirstAggregator : CarryForwardAggregator
{
	private class State : AggregatorState
	{
		public bool HasValue;
		public double Value;
		public double MinValue;
		public double MaxValue;

		public State Clone()
		{
			var clone = new State { HasValue = HasValue, Value = Value, MinValue = MinValue, MaxValue = MaxValue };
			CopyBaseTo(clone);
			return clone;
		}
	}

	private State state = new();

	/// <inheritdoc/>
	public FirstAggregator(TimeSeries source, FixedTimeSeries destination)
		: base(source, destination)
	{
	}

	/// <inheritdoc/>
	protected override void Start(TimeValue record)
	{
		// The last record before the current interval is used to fill the time before the first
		// record that actually lies inside the interval.
		var records = GetRecords(1, true);
		state = BuildState(records);
		LastAddRecordTime = state.LastRecord.Time;   // Accepts any new record for state update if empty
		if (record != default)
			UpdateLastSourceRecordTime(record);

		//Log($"Start -> GenerateValue");
		GenerateValue(state.Clone(), IntervalStartUtc, IntervalEndUtc);
		// Without a record in or before the interval, nothing is left to carry forward
		if (records.Count == 0)
			DeleteDestinationRecord(IntervalStartUtc);

		if (record != default)
			UpdateFollowingIntervals(record, state.LastRecord);
	}

	/// <inheritdoc/>
	protected override void Update(TimeValue record)
	{
		// Missing-rated records have no real value set, don't consider them
		if (!record.IsMissing)
			AddToState(state, record);

		LastAddRecordTime = record.Time;
		UpdateLastSourceRecordTime(record);
		state.LastRecord = record;

		//Log($"Update -> GenerateValue");
		GenerateValue(state.Clone(), IntervalStartUtc, IntervalEndUtc);

		UpdateFollowingIntervals(record, state.LastRecord);
	}

	/// <inheritdoc/>
	protected override void Finish()
	{
		if (LastSourceRecordTime < IntervalEndUtc)
		{
			// This is the last interval, there's nothing beyond this
			//Log($"Finish -> GenerateValue");
			GenerateValue(state.Clone(), IntervalStartUtc, IntervalEndUtc, forceComplete: true);
		}
		// Ignore finishing non-last intervals, they were already complete
	}

	/// <inheritdoc/>
	protected override void RecomputeInterval(
		List<TimeValue> records,
		DateTime intervalStartUtc,
		DateTime intervalEndUtc,
		bool hasLaterRecord)
	{
		GenerateValue(BuildState(records), intervalStartUtc, intervalEndUtc, forceComplete: hasLaterRecord);
	}

	private State BuildState(List<TimeValue> records)
	{
		var newState = new State();
		for (int i = 0; i < records.Count; i++)
		{
			// Missing-rated records have no real value set, don't consider them
			if (!records[i].IsMissing)
				AddToState(newState, records[i]);
		}

		// Remember the last seen record (within or before the interval)
		newState.LastRecord = records.Count > 0 ? records[^1] : TimeValue.Empty;
		return newState;
	}

	private void GenerateValue(State state, DateTime intervalStartUtc, DateTime intervalEndUtc, bool forceComplete = false)
	{
		// An empty LastRecord (no record in or before the interval) has Time == DateTime.MinValue and
		// must not be read as "a later source record exists"; fall back to forceComplete in that case.
		state.IsComplete |= (!state.LastRecord.IsEmpty && state.LastRecord.Time < LastSourceRecordTime) || forceComplete;

		if (!state.IsComplete && !state.LastRecord.IsEmpty && state.LastRecord.Time < intervalStartUtc)
		{
			// The current interval holds only a carried-forward value from before its own start and
			// is not yet complete. Don't write a destination record for it until it gets its own data
			// or is itself finished. (Definitively-complete gap intervals are not affected because
			// their IsComplete is already true above.)
			return;
		}

		if (state.HasValue)
		{
			// The first value is final as soon as it is known: later in-order records never change
			// it, so the result is never provisional
			var flags = state.Flags & ~TimeValueFlags.Provisional;
			var newRecord = new TimeValue(intervalStartUtc, state.Value, state.MinValue, state.MaxValue, flags);
			Log($"GenerateValue (value set): Writing record: {newRecord}");
			destination.AddOrUpdate(newRecord);
		}
		else if (!state.LastRecord.IsEmpty)
		{
			// Only a missing record so far: preserve its Missing mark, but mark it provisional while
			// the interval is open because a later non-missing record would become the first value
			var flags = state.LastRecord.Flags;
			if (!state.IsComplete)
				flags |= TimeValueFlags.Provisional;
			var newRecord = CarryRecord(intervalStartUtc, state.LastRecord, flags);
			Log($"GenerateValue (missing): Writing record: {newRecord}");
			destination.AddOrUpdate(newRecord);
		}
	}

	// First non-missing record wins; its value, range (per source config) and flags are kept.
	private void AddToState(State state, TimeValue record)
	{
		if (!state.HasValue)
		{
			state.HasValue = true;
			state.Value = record.Value;
			state.MinValue = source.Config.HasMinMaxValues ? record.MinValue : record.Value;
			state.MaxValue = source.Config.HasMinMaxValues ? record.MaxValue : record.Value;
			state.Flags = record.Flags & ~TimeValueFlags.Local;
		}
	}

	// Builds a destination record from a source record, carrying its value range per the source config.
	private TimeValue CarryRecord(DateTime time, TimeValue record, TimeValueFlags flags)
	{
		double min = source.Config.HasMinMaxValues ? record.MinValue : record.Value;
		double max = source.Config.HasMinMaxValues ? record.MaxValue : record.Value;
		return new TimeValue(time, record.Value, min, max, flags);
	}
}
