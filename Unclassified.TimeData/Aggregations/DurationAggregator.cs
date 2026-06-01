using Unclassified.TimeData.Storage;

namespace Unclassified.TimeData.Aggregations;

/// <summary>
/// Implements an aggregator that calculates the duration of values in the source series that lie
/// within specified value ranges, for each interval of the destination series, represented in
/// seconds.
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
/// Other source flags are ignored.
/// </para>
/// </remarks>
public class DurationAggregator : Aggregator
{
	private class State
	{
		public double InRangeSeconds;
		public double Seconds;
		public TimeValueFlags Flags;
		public TimeValue LastRecord = TimeValue.Empty;
		public bool IsComplete;

		public State Clone() => new()
		{
			InRangeSeconds = InRangeSeconds,
			Seconds = Seconds,
			Flags = Flags,
			LastRecord = LastRecord,
			IsComplete = IsComplete
		};
	}

	private readonly (double Min, double Max)[] valueRanges;

	private State state = new();

	public DurationAggregator(TimeSeries source, FixedTimeSeries destination, (double Min, double Max)[] valueRanges)
		: base(source, destination)
	{
		this.valueRanges = valueRanges;
	}

	public bool AreValueRangesEqual((double Min, double Max)[] otherValueRanges)
	{
		var ranges = NormalizeValueRanges(valueRanges);
		var otherRanges = NormalizeValueRanges(otherValueRanges);
		return ranges.SequenceEqual(otherRanges);
	}

	private static (double Min, double Max)[] NormalizeValueRanges((double Min, double Max)[] ranges)
	{
		List<(double Min, double Max)> newRanges = [];
		foreach (var range in ranges.OrderBy(r => r.Min))
		{
			if (newRanges.Count == 0 ||
				range.Min > newRanges[^1].Max)
			{
				// Add first or non-overlapping range
				newRanges.Add(range);
			}
			else
			{
				// Extend previous range
				newRanges[^1] = (newRanges[^1].Min, range.Max);
			}
		}
		return [.. newRanges];
	}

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
			{
				// The last record has zero time (not counted) because there is no next value
				if (i < records.Count - 1)
					AddToState(state, IntervalStartUtc, records[i].Time, records[i + 1].Time, records[i].Value);
			}
		}

		// TODO: If a source record has the Missing flag, the destination record should have the Incomplete flag. Apply the same all-missing -> missing logic as in the other aggregators to preserve that mark. Refactor the duplicate code into a base class method after the State class has been refactored.

		// Remember the last seen record (within or before the interval)
		state.LastRecord = records.Count > 0 ? records[^1] : TimeValue.Empty;
		LastAddRecordTime = state.LastRecord.Time;   // Accepts any new record for state update if empty
		if (record != default)
			UpdateLastSourceRecordTime(record);

		GenerateValue(state.Clone(), IntervalStartUtc, IntervalEndUtc);

		if (record != default)
			UpdateFollowingIntervals(record);
	}

	protected override void Update(TimeValue record)
	{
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
				AddToState(state, IntervalStartUtc, state.LastRecord.Time, record.Time, state.LastRecord.Value);
			}

			LastAddRecordTime = record.Time;
			UpdateLastSourceRecordTime(record);
			state.LastRecord = record;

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
								AddToState(otherState, intervalStartUtc, intervalStartUtc, records[i].Time, record.Value);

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
							}
						}
						// otherState.LastRecord must not be set because it would be used to fill
						// the interval with it, but to the wrong (current global) interval end
						// time. We have already filled the interval so that shouldn't happen
						// anymore.
						GenerateValue(otherState, intervalStartUtc, intervalEndUtc, forceComplete: nextRecordExists);
					}
					// Stop after the first interval that has its own values again, our influence
					// ends there
					break;
				}
				else
				{
					// The interval has no own values, so the last value before it applies
					double value = 0;
					if (IsInRange(record.Value))
						value = (intervalEndUtc - intervalStartUtc).TotalSeconds;

					var newRecord = new TimeValue(intervalStart, value, record.Flags);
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
			// Complete the interval here
			if (!state.LastRecord.IsEmpty && !state.LastRecord.IsMissing)
			{
				// Apply the full time span (within the interval) of the last record
				AddToState(state, intervalStartUtc, state.LastRecord.Time, intervalEndUtc, state.LastRecord.Value);
			}
		}
		else
		{
			// Incomplete intervals are marked incomplete to not trigger conditions prematurely
			state.Flags |= TimeValueFlags.Incomplete;

			// Consider the latest source value time for the seconds really covered in the interval
			if (!state.LastRecord.IsEmpty &&
				!state.LastRecord.IsMissing &&
				IsInRange(state.LastRecord.Value))
			{
				if (RawSourceAggregator?.LastSourceRecordTime > LastSourceRecordTime)
				{
					var sourceTime = RawSourceAggregator.LastSourceRecordTime;
					if (sourceTime > IntervalEndUtc)
						sourceTime = IntervalEndUtc;

					double fillSeconds = (sourceTime - LastSourceRecordTime).TotalSeconds;
					state.Seconds += fillSeconds;
					state.InRangeSeconds += fillSeconds;
				}
			}
		}

		if (state.Seconds > 0)
		{
			double value = state.InRangeSeconds;

			var newRecord = new TimeValue(intervalStartUtc, value, state.Flags);
			destination.AddOrUpdate(newRecord);
		}
		else if (!state.LastRecord.IsEmpty && !state.LastRecord.IsMissing)
		{
			// If no seconds are covered in this interval but we have a last record, determine the
			// duration of that
			double value = 0;
			if (IsInRange(state.LastRecord.Value) && state.IsComplete)
				value = (intervalEndUtc - intervalStartUtc).TotalSeconds;

			var newRecord = new TimeValue(intervalStartUtc, value, state.Flags);
			destination.AddOrUpdate(newRecord);
		}
	}

	private void AddToState(State state, DateTime intervalStartUtc, DateTime partBegin, DateTime partEnd, double value)
	{
		if (partBegin < intervalStartUtc)
			partBegin = intervalStartUtc;

		double partSeconds = (partEnd - partBegin).TotalSeconds;
		state.Seconds += partSeconds;
		if (IsInRange(value))
			state.InRangeSeconds += partSeconds;
	}

	private bool IsInRange(double value) => valueRanges.Any(r => r.Min <= value && value <= r.Max);
}
