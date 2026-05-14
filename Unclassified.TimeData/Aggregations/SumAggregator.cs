using Unclassified.TimeData.Storage;

namespace Unclassified.TimeData.Aggregations;

public class SumAggregator : Aggregator
{
	private class State
	{
		public double Sum;
		public TimeValueFlags Flags;
		public TimeValue LastRecord = TimeValue.Empty;
		public bool IsComplete;
		public int TotalCountInInterval;
		public int MissingCountInInterval;

		public State Clone() => new()
		{
			Sum = Sum,
			Flags = Flags,
			LastRecord = LastRecord,
			IsComplete = IsComplete,
			TotalCountInInterval = TotalCountInInterval,
			MissingCountInInterval = MissingCountInInterval
		};
	}

	private State state = new();

	public SumAggregator(TimeSeries source, FixedTimeSeries destination)
		: base(source, destination)
	{
	}

	protected override void Start(TimeValue record)
	{
		state = new();

		var records = GetRecords(0, 0);
		for (int i = 0; i < records.Count; i++)
		{
			state.TotalCountInInterval++;
			if (records[i].IsMissing)
				state.MissingCountInInterval++;
			// Missing-rated records have no real value set, don't consider them
			if (!records[i].IsMissing)
				AddToState(state, records[i].Value);
			UpdateFlags(ref state.Flags, records[i].Flags);
		}
		// Deviating from the usual flags aggregation, all missing records in the interval
		// (or no record but a missing record from before) makes the aggregated record missing as
		// well to preserve that mark.
		if (state.MissingCountInInterval == state.TotalCountInInterval &&
			state.Flags == TimeValueFlags.Incomplete)
		{
			state.Flags = TimeValueFlags.Missing;
		}

		// Remember the last seen record (within or before the interval)
		state.LastRecord = records.Count > 0 ? records[^1] : TimeValue.Empty;
		LastAddRecordTime = state.LastRecord.Time;   // Accepts any new record for state update if empty
		if (record != default)
			UpdateLastSourceRecordTime(record);

		//Log($"Start -> GenerateValue");
		GenerateValue(state.Clone(), IntervalStartUtc);
	}

	protected override void Update(TimeValue record)
	{
		state.TotalCountInInterval++;
		if (record.IsMissing)
			state.MissingCountInInterval++;

		if (!record.IsMissing)
			AddToState(state, record.Value);

		UpdateFlags(ref state.Flags, record.Flags);
		if (state.MissingCountInInterval == state.TotalCountInInterval &&
			state.Flags == TimeValueFlags.Incomplete)
		{
			state.Flags = TimeValueFlags.Missing;
		}
		LastAddRecordTime = record.Time;
		UpdateLastSourceRecordTime(record);
		state.LastRecord = record;

		//Log($"Update -> GenerateValue");
		GenerateValue(state.Clone(), IntervalStartUtc);
	}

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
			// Incomplete intervals are marked incomplete to not trigger conditions prematurely
			if (state.Flags != TimeValueFlags.Missing)
				state.Flags |= TimeValueFlags.Incomplete;
		}

		if (state.TotalCountInInterval > 0)
		{
			var newRecord = new TimeValue(intervalStartUtc, state.Sum, state.Flags);
			Log($"GenerateValue: Writing record: {newRecord}");
			destination.AddOrUpdate(newRecord);
		}
	}

	private static void AddToState(State state, double value)
	{
		state.Sum += value;
	}
}
