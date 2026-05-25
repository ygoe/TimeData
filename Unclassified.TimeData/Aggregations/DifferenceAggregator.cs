using Unclassified.TimeData.Storage;

namespace Unclassified.TimeData.Aggregations;

public class DifferenceAggregator : Aggregator
{
	private class State
	{
		public double? Diff;
		public TimeValueFlags Flags;
		public TimeValue LastRecord = TimeValue.Empty;
		public bool IsComplete;
		public int TotalCountInInterval;
		public int MissingCountInInterval;

		public State Clone() => new()
		{
			Diff = Diff,
			Flags = Flags,
			LastRecord = LastRecord,
			IsComplete = IsComplete,
			TotalCountInInterval = TotalCountInInterval,
			MissingCountInInterval = MissingCountInInterval
		};
	}

	private State state = new();

	public DifferenceAggregator(TimeSeries source, FixedTimeSeries destination, bool negateDifferences, double? maxPositiveChangeRate, double? maxNegativeChangeRate)
		: base(source, destination)
	{
		NegateDifferences = negateDifferences;
		MaxPositiveChangeRate = maxPositiveChangeRate;
		MaxNegativeChangeRate = maxNegativeChangeRate;
	}

	public bool NegateDifferences { get; set; }

	public double? MaxPositiveChangeRate { get; }

	public double? MaxNegativeChangeRate { get; }

	protected override void Start(TimeValue record)
	{
		state = new();

		// The last record before the current interval is used to fill the time before the first
		// record that actually lies inside the interval.
		var records = GetRecords(1, 0);
		int startIndex = 0;
		if (records.Count >= 2 && records[1].Time == IntervalStartUtc)
		{
			// The first record is the last from the previous interval. The second is exactly on its
			// interval start time, so we only take the previous interval's lst record as a baseline
			// and don't add it to the current interval's state.
			startIndex = 1;
			state.LastRecord = records[0];
		}
		for (int i = startIndex; i < records.Count; i++)
		{
			if (records[i].Time >= IntervalStartUtc)
			{
				state.TotalCountInInterval++;
				if (records[i].IsMissing)
					state.MissingCountInInterval++;

				// Missing-rated records have no real value set, don't consider them
				if (!records[i].IsMissing)
				{
					AddToState(state, records[i].Time, records[i].Value);
				}
				UpdateFlags(ref state.Flags, records[i].Flags);
			}
			state.LastRecord = records[i];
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
		GenerateValue(state.Clone(), IntervalStartUtc, IntervalEndUtc);

		if (record != default)
			UpdateFollowingIntervals(record);
	}

	protected override void Update(TimeValue record)
	{
		state.TotalCountInInterval++;
		if (record.IsMissing)
			state.MissingCountInInterval++;

		// Missing-rated records have no real value set, don't consider them
		if (!state.LastRecord.IsEmpty)
		{
			if (!state.LastRecord.IsMissing)
			{
				// There is a valid record before this, regard the time span between these last two
				// records.
				// Apply the full time span (within the interval) of the previous last record.
				// The new record has zero time for now, it will be applied with the next record
				// when its valid time span is known.
				// Missing-rated records have no real value set, don't consider them
				if (!record.IsMissing)
				{
					AddToState(state, record.Time, record.Value);
				}
			}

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
			GenerateValue(state.Clone(), IntervalStartUtc, IntervalEndUtc);
		}
		else
		{
			UpdateLastSourceRecordTime(record);
			state.LastRecord = record;
		}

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
		if (record.Time == LastAddRecordTime && LastSourceRecordTime >= IntervalEndUtc)
		{
			// The updated record is the last of its interval, and there are more intervals in the
			// source series
			var intervalStart = IntervalEnd;
			var otherState = new State() { LastRecord = state.LastRecord };
			while (true)
			{
				var intervalEnd = intervalStart + destination.Config.Interval;
				var records = source.GetRange(intervalStart, intervalEnd.AddTicks(-1)).ToList();
				bool nextRecordExists = source.GetFirst(intervalEnd, 1).Any();
				var intervalStartUtc = intervalStart;
				source.AdaptTimeZone(ref intervalStartUtc, useUniversalTime: true);
				var intervalEndUtc = intervalEnd;
				source.AdaptTimeZone(ref intervalEndUtc, useUniversalTime: true);
				if (records.Count > 0)
				{
					for (int i = 0; i < records.Count; i++)
					{
						if (!otherState.LastRecord.IsMissing)
						{
							// Missing-rated records have no real value set, don't consider them
							if (!records[i].IsMissing)
							{
								AddToState(otherState, records[i].Time, records[i].Value);
							}
						}
						UpdateFlags(ref otherState.Flags, records[i].Flags);
						otherState.LastRecord = records[i];
					}
					// TODO: Maybe the missing-entry logic from Start() needs to be added here, too?
					// otherState.LastRecord must not be set because it would be used to fill
					// the interval with it, but to the wrong (current global) interval end
					// time. We have already filled the interval so that shouldn't be done
					// anymore.
					//Log($"UpdateFollowingIntervals (new interval) -> GenerateValue");
					GenerateValue(otherState, intervalStartUtc, intervalEndUtc, forceComplete: nextRecordExists);

					// Stop after the first interval that has its own values again, our influence
					// ends there
					break;
				}
				else
				{
					// The interval has no own values
					var newRecord = TimeValue.EmptyFor(intervalStart);
					Log($"UpdateFollowingIntervals (empty interval): Writing record: {newRecord}");
					destination.AddOrUpdate(newRecord);
				}
				intervalStart = intervalEnd;
				otherState = new() { LastRecord = otherState.LastRecord };
			}
		}
	}

	private void GenerateValue(State state, DateTime intervalStartUtc, DateTime intervalEndUtc, bool forceComplete = false)
	{
		state.IsComplete |= state.LastRecord.Time < LastSourceRecordTime || forceComplete;

		if (!state.IsComplete)
		{
			// Incomplete intervals are marked incomplete to not trigger conditions prematurely
			if (state.Flags != TimeValueFlags.Missing)
				state.Flags |= TimeValueFlags.Incomplete;
		}

		if (state.Diff != null)
		{
			var newRecord = new TimeValue(intervalStartUtc, (double)state.Diff, state.Flags);
			Log($"GenerateValue: Writing record: {newRecord}");
			destination.AddOrUpdate(newRecord);
		}
	}

	private void AddToState(State state, DateTime time, double value)
	{
		if (!state.LastRecord.IsEmpty && !state.LastRecord.IsMissing)
		{
			double secondsPassed = (time - state.LastRecord.Time).TotalSeconds;
			if (secondsPassed == 0)
				throw new InvalidOperationException("Adding same time to state is not allowed.");

			double valueChange = value - state.LastRecord.Value;
			if (NegateDifferences)
				valueChange = -valueChange;
			if (valueChange > 0 && valueChange / secondsPassed > MaxPositiveChangeRate)
				return;
			if (valueChange < 0 && -valueChange / secondsPassed > MaxNegativeChangeRate)
				return;

			state.Diff ??= 0;
			state.Diff += valueChange;
		}
	}
}
