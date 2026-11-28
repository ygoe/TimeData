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
public class AverageAggregator : CarryForwardAggregator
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

	/// <inheritdoc/>
	protected override void Start(TimeValue record)
	{
		// The last record before the current interval is used to fill the time before the first
		// record that actually lies inside the interval.
		var records = GetRecords(1, true);
		state = BuildState(records, IntervalStartUtc);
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
		var intervalState = BuildState(records, intervalStartUtc);
		GenerateValue(intervalState, intervalStartUtc, intervalEndUtc, forceComplete: hasLaterRecord);
	}

	private State BuildState(List<TimeValue> records, DateTime intervalStartUtc)
	{
		var newState = new State();
		for (int i = 0; i < records.Count; i++)
		{
			newState.CountRecord(records[i]);
			// Missing-rated records have no real value set, don't consider them
			if (!records[i].IsMissing)
			{
				// The last record has zero time (not counted) because there is no next value
				if (i < records.Count - 1)
					AddToState(newState, intervalStartUtc, records[i].Time, records[i + 1].Time, records[i].Value);

				UpdateMinMax(ref newState.Min, ref newState.Max, records[i]);
			}
			UpdateFlags(ref newState.Flags, records[i].Flags);
		}
		// Deviating from the usual flags aggregation, all missing records in the interval
		// (or no record but a missing record from before) makes the aggregated record missing as
		// well to preserve that mark.
		newState.ApplyAllMissingToMissing();

		// Remember the last seen record (within or before the interval)
		newState.LastRecord = records.Count > 0 ? records[^1] : TimeValue.Empty;
		return newState;
	}

	private void GenerateValue(State state, DateTime intervalStartUtc, DateTime intervalEndUtc, bool forceComplete = false)
	{
		// An empty LastRecord (no record in or before the interval) has Time == DateTime.MinValue and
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
					if (sourceTime > intervalEndUtc)
						sourceTime = intervalEndUtc;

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
