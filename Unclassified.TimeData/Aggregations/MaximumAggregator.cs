using Unclassified.TimeData.Storage;

namespace Unclassified.TimeData.Aggregations;

/// <summary>
/// Implements an aggregator that calculates the maximum of values in the source series for each
/// interval of the destination series.
/// </summary>
/// <remarks>
/// <para>
/// This aggregator considers the last record of the previous interval as still valid from the
/// beginning of the current interval (carry-forward), unless there is a record directly at the
/// interval start time.
/// </para>
/// <para>
/// If all source records in the interval are <see cref="TimeValueFlags.Missing"/> (and also the
/// previous interval's last record, if considered), the resulting record is also marked as
/// <see cref="TimeValueFlags.Missing"/> to preserve that mark.
/// Other source flags are handled as described for <see cref="Aggregator.UpdateFlags"/>.
/// </para>
/// </remarks>
public class MaximumAggregator : IntervalAggregator
{
	private class State : AggregatorState
	{
		public double Max = double.NegativeInfinity;

		public State Clone()
		{
			var clone = new State { Max = Max };
			CopyBaseTo(clone);
			return clone;
		}
	}

	private State state = new();

	/// <inheritdoc/>
	public MaximumAggregator(TimeSeries source, FixedTimeSeries destination)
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
			state.CountRecord(records[i]);
			// Missing-rated records have no real value set, don't consider them
			if (!records[i].IsMissing)
			{
				double value = source.Config.HasMinMaxValues ? records[i].MaxValue : records[i].Value;
				AddToState(state, value);
			}
			UpdateFlags(ref state.Flags, records[i].Flags);
		}
		// Deviating from the usual flags aggregation, all missing records in the interval
		// (or no record but a missing record from before) makes the aggregated record missing as
		// well to preserve that mark.
		state.ApplyAllMissingToMissing();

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
		state.CountRecord(record);

		// Missing-rated records have no real value set, don't consider them
		if (!record.IsMissing)
		{
			double value = source.Config.HasMinMaxValues ? record.MaxValue : record.Value;
			AddToState(state, value);
		}

		UpdateFlags(ref state.Flags, record.Flags);
		state.ApplyAllMissingToMissing();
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

						// Cover the time between the interval start and the first interval record.
						// The carry value only fills the gap before the first record; later records
						// contribute their own values inside the loop.
						if (!carry.IsEmpty && !carry.IsMissing)
						{
							double value = source.Config.HasMinMaxValues ? carry.MaxValue : carry.Value;
							AddToState(otherState, value);
						}

						for (int i = 0; i < records.Count; i++)
						{
							// Missing-rated records have no real value set, don't consider them
							if (!records[i].IsMissing)
							{
								double value = source.Config.HasMinMaxValues ? records[i].MaxValue : records[i].Value;
								AddToState(otherState, value);
								UpdateFlags(ref otherState.Flags, records[i].Flags);
							}
						}
						// otherState.LastRecord is deliberately left empty: setting it would make
						// GenerateValue fill the interval with that value up to the (wrong, current
						// global) interval end time, but the interval is already filled here. The
						// all-missing-to-Missing preservation from Start() is not needed in this
						// path: ApplyAllMissingToMissing only adjusts the flags when every record
						// is missing, but then no value is accumulated and, with LastRecord empty,
						// GenerateValue writes no record at all, so there is nothing to fix up.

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
					var newRecord = new TimeValue(intervalStart, carry.Value, carry.Value, carry.Value, carry.Flags);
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

		// Unlike the time-weighted aggregators, min/max needs no interval-completion step here: the
		// aggregation isn't time-weighted, and the last record's value was already folded into the
		// accumulator when the record was processed, so re-adding it would be a no-op.
		if (!state.IsComplete)
		{
			// Unfinished intervals are marked provisional to not trigger conditions prematurely
			if (state.Flags != TimeValueFlags.Missing)
				state.Flags |= TimeValueFlags.Provisional;
		}

		if (!double.IsInfinity(state.Max))
		{
			var newRecord = new TimeValue(intervalStartUtc, state.Max, state.Flags);
			Log($"GenerateValue (max set): Writing record: {newRecord}");
			destination.AddOrUpdate(newRecord);
		}
		else if (!state.LastRecord.IsEmpty /*&& !state.LastRecord.IsMissing*/)
		{
			// If no seconds are covered in this interval but we have a last record, use that as the
			// value
			var newRecord = new TimeValue(intervalStartUtc, state.LastRecord.Value, state.Flags);
			Log($"GenerateValue (max unset): Writing record: {newRecord}");
			destination.AddOrUpdate(newRecord);
		}
	}

	private static void AddToState(State state, double value)
	{
		if (value > state.Max)
			state.Max = value;
	}
}
