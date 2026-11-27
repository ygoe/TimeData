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
public class FirstAggregator : IntervalAggregator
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

	// Carries the last value forward, so a completed interval without its own records still gets a record.
	protected override bool FillsEmptyIntervals => true;

	protected override void Start(TimeValue record)
	{
		state = new();

		// The last record before the current interval is used to fill the time before the first
		// record that actually lies inside the interval.
		var records = GetRecords(1, true);
		for (int i = 0; i < records.Count; i++)
		{
			// Missing-rated records have no real value set, don't consider them
			if (!records[i].IsMissing)
				AddToState(state, records[i]);
		}

		// Remember the last seen record (within or before the interval)
		state.LastRecord = records.Count > 0 ? records[^1] : TimeValue.Empty;
		LastAddRecordTime = state.LastRecord.Time;   // Accepts any new record for state update if empty
		if (record != default)
			UpdateLastSourceRecordTime(record);

		//Log($"Start -> GenerateValue");
		GenerateValue(state.Clone(), IntervalStartUtc, IntervalEndUtc);
		// Without a record in or before the interval, nothing is left to carry forward
		if (records.Count == 0)
			DeleteDestinationRecord(IntervalStartUtc);

		if (record != default)
			UpdateFollowingIntervals(record);
	}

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

		UpdateFollowingIntervals(record);
	}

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

	private void UpdateFollowingIntervals(TimeValue record)
	{
		if (IsLastRecordOfInterval(record) && LastSourceRecordTime >= IntervalEndUtc)
		{
			// The updated record is the last of its interval, and there are more intervals in the
			// source series
			var intervalStart = IntervalEnd;
			// The record itself for an addition, the remaining last record for a deletion
			var carry = state.LastRecord;
			while (true)
			{
				var intervalEnd = intervalStart + destination.Config.Interval;
				var records = source.GetRange(intervalStart, intervalEnd.AddTicks(-1)).ToList();
				bool nextRecordExists = source.GetFirst(intervalEnd, 1).Any();
				if (records.Count == 0 && !nextRecordExists)
				{
					// The source has no record in or after this interval, so the following
					// interval with own values that LastSourceRecordTime promised does not
					// exist: the reads above see the final storage state, while that time only
					// reflects the record events processed so far and stays ahead when later
					// records were deleted in a batch whose deletion events are still queued.
					// Walking on would never find such an interval.
					break;
				}
				var intervalStartUtc = intervalStart;
				source.AdaptTimeZone(ref intervalStartUtc, useUniversalTime: true);
				var intervalEndUtc = intervalEnd;
				source.AdaptTimeZone(ref intervalEndUtc, useUniversalTime: true);
				if (records.Count > 0)
				{
					if (records[0].Time > intervalStartUtc)
					{
						// The interval doesn't start immediately with its own value, so the
						// previous interval still affects this
						var otherState = new State();

						// The carried value is valid at the interval start, so it is the first value
						if (!carry.IsEmpty && !carry.IsMissing)
							AddToState(otherState, carry);

						for (int i = 0; i < records.Count; i++)
						{
							// Missing-rated records have no real value set, don't consider them
							if (!records[i].IsMissing)
								AddToState(otherState, records[i]);
						}
						// otherState.LastRecord is deliberately left empty: setting it would make
						// GenerateValue fill the interval with that value up to the (wrong, current
						// global) interval end time, but the interval is already filled here.

						//Log($"UpdateFollowingIntervals (new interval) -> GenerateValue");
						GenerateValue(otherState, intervalStartUtc, intervalEndUtc, forceComplete: nextRecordExists);
					}
					// Stop after the first interval that has its own values again, our influence
					// ends there
					break;
				}
				else if (carry.IsEmpty)
				{
					// The interval has no own values and there is no value before it
					DeleteDestinationRecord(intervalStartUtc);
				}
				else
				{
					// The interval has no own values, so the last value before it applies
					var newRecord = CarryRecord(intervalStart, carry, carry.Flags);
					Log($"UpdateFollowingIntervals (empty interval): Writing record: {newRecord}");
					destination.AddOrUpdate(newRecord);
				}
				intervalStart = intervalEnd;
			}
		}
	}

	private void GenerateValue(State state, DateTime intervalStartUtc, DateTime intervalEndUtc, bool forceComplete = false)
	{
		// An empty LastRecord (as left by UpdateFollowingIntervals) has Time == DateTime.MinValue and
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
