using Unclassified.TimeData.Storage;

namespace Unclassified.TimeData.Aggregations;

/// <summary>
/// Implements an aggregator that calculates the sum of values in the source series for each
/// interval of the destination series.
/// </summary>
/// <remarks>
/// <para>
/// This aggregator does not consider any records outside the current interval.
/// </para>
/// <para>
/// For intervals without any source records, no record is written to the destination.
/// If all source records are <see cref="TimeValueFlags.Missing"/>, the resulting record is also
/// marked as <see cref="TimeValueFlags.Missing"/> to preserve that mark.
/// Other source flags are handled as described for <see cref="Aggregator.UpdateFlags"/> with
/// <c>allRatings</c> set to <see langword="false"/>.
/// </para>
/// </remarks>
public class SumAggregator : IntervalAggregator
{
	private class State : AggregatorState
	{
		public double Sum;

		public State Clone()
		{
			var clone = new State { Sum = Sum };
			CopyBaseTo(clone);
			return clone;
		}
	}

	private State state = new();

	/// <inheritdoc/>
	public SumAggregator(TimeSeries source, FixedTimeSeries destination)
		: base(source, destination)
	{
	}

	/// <inheritdoc/>
	/// <remarks>
	/// Writes no record for an interval that has no source records of its own (no carry-forward).
	/// </remarks>
	protected override bool FillsEmptyIntervals => false;

	/// <inheritdoc/>
	protected override void Start(TimeValue record)
	{
		state = new();

		var records = GetRecords(0, false);
		for (int i = 0; i < records.Count; i++)
		{
			state.CountRecord(records[i]);
			// Missing-rated records have no real value set, don't consider them
			if (!records[i].IsMissing)
				AddToState(state, records[i].Value);
			UpdateFlags(ref state.Flags, records[i].Flags, allRatings: false);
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
		GenerateValue(state.Clone(), IntervalStartUtc);
	}

	/// <inheritdoc/>
	protected override void Update(TimeValue record)
	{
		state.CountRecord(record);

		if (!record.IsMissing)
			AddToState(state, record.Value);

		UpdateFlags(ref state.Flags, record.Flags, allRatings: false);
		state.ApplyAllMissingToMissing();
		LastAddRecordTime = record.Time;
		UpdateLastSourceRecordTime(record);
		state.LastRecord = record;

		//Log($"Update -> GenerateValue");
		GenerateValue(state.Clone(), IntervalStartUtc);
	}

	/// <inheritdoc/>
	protected override void Finish()
	{
		if (LastSourceRecordTime < IntervalEndUtc)
		{
			// This is the last interval, there's nothing beyond this
			//Log($"Finish -> GenerateValue");
			GenerateValue(state.Clone(), IntervalStartUtc, forceComplete: true);
		}
		// Ignore finishing non-last intervals, they were already complete
	}

	private void GenerateValue(State state, DateTime intervalStartUtc, bool forceComplete = false)
	{
		state.IsComplete |= state.LastRecord.Time < LastSourceRecordTime || forceComplete;

		if (!state.IsComplete)
		{
			// Unfinished intervals are marked provisional to not trigger conditions prematurely
			if (state.Flags != TimeValueFlags.Missing)
				state.Flags |= TimeValueFlags.Provisional;
		}

		if (state.TotalCountInInterval > 0)
		{
			var newRecord = new TimeValue(intervalStartUtc, state.Sum, state.Flags);
			Log($"GenerateValue: Writing record: {newRecord}");
			destination.AddOrUpdate(newRecord);
		}
		else
		{
			DeleteDestinationRecord(intervalStartUtc);
		}
	}

	private static void AddToState(State state, double value)
	{
		state.Sum += value;
	}
}
