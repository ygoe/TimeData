using Unclassified.TimeData.Storage;

namespace Unclassified.TimeData.Aggregations;

/// <summary>
/// Implements an aggregator that calculates the minimum of values in the source series for each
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
public class MinimumAggregator : Aggregator
{
	private class State
	{
		public double Min = double.PositiveInfinity;
		public TimeValueFlags Flags;
		public TimeValue LastRecord = TimeValue.Empty;
		public bool IsComplete;
		public int TotalCountInInterval;
		public int MissingCountInInterval;

		public State Clone() => new()
		{
			Min = Min,
			Flags = Flags,
			LastRecord = LastRecord,
			IsComplete = IsComplete,
			TotalCountInInterval = TotalCountInInterval,
			MissingCountInInterval = MissingCountInInterval
		};
	}

	private State state = new();

	public MinimumAggregator(TimeSeries source, FixedTimeSeries destination)
		: base(source, destination)
	{
	}

	protected override void Start(TimeValue record)
	{
		state = new();

		// The last record before the current interval is used to fill the time before the first
		// record that actually lies inside the interval.
		var records = GetRecords(1, true);
		for (int i = 0; i < records.Count; i++)
		{
			if (records[i].Time >= IntervalStartUtc)
			{
				state.TotalCountInInterval++;
				if (records[i].IsMissing)
					state.MissingCountInInterval++;
			}
			// Missing-rated records have no real value set, don't consider them
			if (!records[i].IsMissing)
			{
				double value = source.Config.HasMinMaxValues ? records[i].MinValue : records[i].Value;
				AddToState(state, value);
			}
			UpdateFlags(ref state.Flags, records[i].Flags);
		}
		// Deviating from the usual flags aggregation, all missing records in the interval
		// (or no record but a missing record from before) makes the aggregated record missing as
		// well to preserve that mark.
		// TODO: Testing for the Incomplete flags exactly can't tell apart previous interval's last record of Missing and Unrated. We want this for Missing only.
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
				double lastValue = source.Config.HasMinMaxValues ? state.LastRecord.MinValue : state.LastRecord.Value;
				AddToState(state, lastValue);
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
					if (records[0].Time > intervalStartUtc)
					{
						// The interval doesn't start immediately with its own value, so the
						// previous interval still affects this
						var otherState = new State();
						for (int i = 0; i < records.Count; i++)
						{
							// Cover the time between the interval start and the first interval record
							if (!record.IsMissing)
							{
								double value = source.Config.HasMinMaxValues ? record.MinValue : record.Value;
								AddToState(otherState, value);
							}

							// Missing-rated records have no real value set, don't consider them
							if (!records[i].IsMissing)
							{
								double value = source.Config.HasMinMaxValues ? records[i].MinValue : records[i].Value;
								AddToState(otherState, value);
								UpdateFlags(ref otherState.Flags, records[i].Flags);
							}
						}
						// TODO: Maybe the missing-entry logic from Start() needs to be added here, too?
						// otherState.LastRecord must not be set because it would be used to fill
						// the interval with it, but to the wrong (current global) interval end
						// time. We have already filled the interval so that shouldn't be done
						// anymore.
						//Log($"UpdateFollowingIntervals (new interval) -> GenerateValue");
						GenerateValue(otherState, intervalStartUtc, intervalEndUtc, forceComplete: nextRecordExists);
					}
					// Stop after the first interval that has its own values again, our influence
					// ends there
					break;
				}
				else
				{
					// The interval has no own values, so the last value before it applies
					var newRecord = new TimeValue(intervalStart, record.Value, record.Value, record.Value, record.Flags);
					Log($"UpdateFollowingIntervals (empty interval): Writing record: {newRecord}");
					destination.AddOrUpdate(newRecord);
				}
				intervalStart = intervalEnd;
			}
		}
	}

	private void GenerateValue(State state, DateTime intervalStartUtc, DateTime intervalEndUtc, bool forceComplete = false)
	{
		state.IsComplete |= state.LastRecord.Time < LastSourceRecordTime || forceComplete;

		if (state.IsComplete)
		{
			// Complete the interval here - TODO: This should not be needed for this aggregator (also MaximumAggregator)
			if (!state.LastRecord.IsEmpty && !state.LastRecord.IsMissing)
			{
				// Apply the full time span (within the interval) of the last record
				double lastValue = source.Config.HasMinMaxValues ? state.LastRecord.MinValue : state.LastRecord.Value;
				AddToState(state, lastValue);
			}
		}
		else
		{
			// Incomplete intervals are marked incomplete to not trigger conditions prematurely
			if (state.Flags != TimeValueFlags.Missing)
				state.Flags |= TimeValueFlags.Incomplete;
		}

		if (!double.IsInfinity(state.Min))
		{
			var newRecord = new TimeValue(intervalStartUtc, state.Min, state.Flags);
			Log($"GenerateValue (min set): Writing record: {newRecord}");
			destination.AddOrUpdate(newRecord);
		}
		else if (!state.LastRecord.IsEmpty /*&& !state.LastRecord.IsMissing*/)
		{
			// If no seconds are covered in this interval but we have a last record, use that as the
			// value
			var newRecord = new TimeValue(intervalStartUtc, state.LastRecord.Value, state.Flags);
			Log($"GenerateValue (min unset): Writing record: {newRecord}");
			destination.AddOrUpdate(newRecord);
		}
	}

	private static void AddToState(State state, double value)
	{
		if (value < state.Min)
			state.Min = value;
	}
}
