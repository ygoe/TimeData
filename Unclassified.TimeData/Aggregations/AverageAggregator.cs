using Unclassified.TimeData.Storage;

namespace Unclassified.TimeData.Aggregations;

// TODO: avg/min/max aggregators should be pretty much identical except for the value calculation, so maybe a common base class can be extracted from them to reduce code duplication and make it easier to maintain. If Avg is too different (it uses time-weighing), consider only merging min and max.

/// <summary>
/// Implements an aggregator that calculates the average value of the source records for each
/// destination interval, weighted by the time they cover in that interval.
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
/// <para>
/// Any value that has just been added to the source series will not be reflected in the average
/// value until the next record is added or the interval is completed, because the covered time span
/// of the previous last record needs to be closed by the new record to have any weight in the
/// average.
/// </para>
/// </remarks>
public class AverageAggregator : IntervalAggregator
{
	private class State : AggregatorState
	{
		public double Sum;
		public double Seconds;
		public double Min = double.PositiveInfinity;
		public double Max = double.NegativeInfinity;

		public State Clone()
		{
			var clone = new State
			{
				Sum = Sum,
				Seconds = Seconds,
				Min = Min,
				Max = Max
			};
			CopyBaseTo(clone);
			return clone;
		}
	}

	private State state = new();

	/// <inheritdoc/>
	public AverageAggregator(TimeSeries source, FixedTimeSeries destination)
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
				// The last record has zero time (not counted) because there is no next value
				if (i < records.Count - 1)
					AddToState(state, IntervalStartUtc, records[i].Time, records[i + 1].Time, records[i].Value);

				UpdateMinMax(ref state.Min, ref state.Max, records[i]);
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
		if (!state.LastRecord.IsMissing)
		{
			// There is a valid record before this, regard the time span between these last two
			// records.
			// Apply the full time span (within the interval) of the previous last record.
			// The new record has zero time for now, it will be applied with the next record
			// when its valid time span is known.
			AddToState(state, IntervalStartUtc, state.LastRecord.Time, record.Time, state.LastRecord.Value);
		}

		UpdateMinMax(ref state.Min, ref state.Max, record);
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
						if (!carry.IsEmpty)
							UpdateMinMax(ref otherState.Min, ref otherState.Max, carry);

						// Cover the time between the interval start and the first interval record.
						// The carry value only fills the gap before records[0]; the spans between
						// later records are covered by their own values inside the loop.
						if (!carry.IsEmpty && !carry.IsMissing)
							AddToState(otherState, intervalStartUtc, intervalStartUtc, records[0].Time, carry.Value);

						for (int i = 0; i < records.Count; i++)
						{
							// Missing-rated records have no real value set, don't consider them
							if (!records[i].IsMissing)
							{
								// If there is no record after the interval, the last record has
								// zero time (not counted)
								if (nextRecordExists || i < records.Count - 1)
								{
									var partEnd = i < records.Count - 1 ? records[i + 1].Time : intervalEndUtc;
									AddToState(otherState, intervalStartUtc, records[i].Time, partEnd, records[i].Value);
								}
								UpdateMinMax(ref otherState.Min, ref otherState.Max, records[i]);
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

		if (state.IsComplete)
		{
			// Complete the interval here
			if (!state.LastRecord.IsEmpty && !state.LastRecord.IsMissing)
			{
				// Apply the full time span (within the interval) of the last record
				AddToState(state, intervalStartUtc, state.LastRecord.Time, intervalEndUtc, state.LastRecord.Value);
			}
		}
		else
		{
			// Unfinished intervals are marked provisional to not trigger conditions prematurely
			if (state.Flags != TimeValueFlags.Missing)
				state.Flags |= TimeValueFlags.Provisional;

			// Consider the latest source value time for the seconds really covered in the interval
			if (!state.LastRecord.IsEmpty && !state.LastRecord.IsMissing)
			{
				if (RawSourceAggregator?.LastSourceRecordTime > LastSourceRecordTime)
				{
					var sourceTime = RawSourceAggregator.LastSourceRecordTime;
					if (sourceTime > IntervalEndUtc)
						sourceTime = IntervalEndUtc;

					double fillSeconds = (sourceTime - LastSourceRecordTime).TotalSeconds;
					state.Seconds += fillSeconds;
					state.Sum += state.LastRecord.Value * fillSeconds;
				}
			}
		}

		if (!state.IsComplete && state.Seconds <= 0 &&
			!state.LastRecord.IsEmpty && state.LastRecord.Time < intervalStartUtc)
		{
			// The current interval holds only a carried-forward value from before its own start, is
			// not yet complete, and nothing covers any of its time (no own record, and no connected
			// raw-source aggregator extends into it). Don't write a destination record for it until
			// it gets its own data, a raw source extends into it, or it is itself finished.
			// (Definitively-complete gap intervals are unaffected because their IsComplete is true.)
			return;
		}

		if (state.Seconds > 0)
		{
			double value = state.Sum / state.Seconds;
			if (double.IsInfinity(state.Min) || double.IsInfinity(state.Max))
				state.Min = state.Max = value;

			var newRecord = new TimeValue(intervalStartUtc, value, state.Min, state.Max, state.Flags);
			Log($"GenerateValue (seconds > 0): Writing record: {newRecord}");
			destination.AddOrUpdate(newRecord);
		}
		else if (!state.LastRecord.IsEmpty /*&& !state.LastRecord.IsMissing*/)
		{
			// If no seconds are covered in this interval but we have a last record, use that as the
			// value
			if (double.IsInfinity(state.Min) || double.IsInfinity(state.Max))
				state.Min = state.Max = state.LastRecord.Value;

			var newRecord = new TimeValue(intervalStartUtc, state.LastRecord.Value, state.Min, state.Max, state.Flags);
			Log($"GenerateValue (seconds == 0): Writing record: {newRecord}");
			destination.AddOrUpdate(newRecord);
		}
	}

	private static void AddToState(State state, DateTime intervalStartUtc, DateTime partBegin, DateTime partEnd, double value)
	{
		if (partBegin < intervalStartUtc)
			partBegin = intervalStartUtc;

		double partSeconds = (partEnd - partBegin).TotalSeconds;
		state.Sum += value * partSeconds;
		state.Seconds += partSeconds;
	}
}
