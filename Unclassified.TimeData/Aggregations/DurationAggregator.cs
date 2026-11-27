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
public class DurationAggregator : IntervalAggregator
{
	private class State : AggregatorState
	{
		public double InRangeSeconds;
		public double Seconds;

		public State Clone()
		{
			var clone = new State
			{
				InRangeSeconds = InRangeSeconds,
				Seconds = Seconds
			};
			CopyBaseTo(clone);
			return clone;
		}
	}

	private State state = new();

	/// <inheritdoc/>
	public DurationAggregator(TimeSeries source, FixedTimeSeries destination)
		: base(source, destination)
	{
	}

	/// <summary>
	/// Gets the value ranges whose durations are accumulated. A source value counts towards the
	/// result for as long as it lies within any of these (inclusive) ranges.
	/// </summary>
	public required (double Min, double Max)[] ValueRanges { get; init; }

	public bool AreValueRangesEqual((double Min, double Max)[] otherValueRanges)
	{
		var ranges = NormalizeValueRanges(ValueRanges);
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
			}
		}
		// A missing source value means we don't know the value during that time, so the duration is
		// incomplete. If every record is missing (and no valid value carries forward), the whole
		// record is marked missing. Other source flags are ignored, as the result is a time, not a
		// value.
		UpdateMissingFlags(state);

		// Remember the last seen record (within or before the interval)
		state.LastRecord = records.Count > 0 ? records[^1] : TimeValue.Empty;
		LastAddRecordTime = state.LastRecord.Time;   // Accepts any new record for state update if empty
		if (record != default)
			UpdateLastSourceRecordTime(record);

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

		// See the comment in Start for the missing-flag handling.
		UpdateMissingFlags(state);
		LastAddRecordTime = record.Time;
		UpdateLastSourceRecordTime(record);
		state.LastRecord = record;

		GenerateValue(state.Clone(), IntervalStartUtc, IntervalEndUtc);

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
						// The carried-forward previous record affects the interval, count it too.
						if (!carry.IsEmpty)
							otherState.CountRecord(carry);

						// Cover the time between the interval start and the first interval record.
						// The carry value only fills the gap before records[0]; the spans between
						// later records are covered by their own values inside the loop.
						if (!carry.IsEmpty && !carry.IsMissing)
							AddToState(otherState, intervalStartUtc, intervalStartUtc, records[0].Time, carry.Value);

						for (int i = 0; i < records.Count; i++)
						{
							otherState.CountRecord(records[i]);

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
						// See the comment in Start for the missing-flag handling.
						UpdateMissingFlags(otherState);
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
				else if (carry.IsEmpty)
				{
					// The interval has no own values and there is no value before it
					DeleteDestinationRecord(intervalStartUtc);
				}
				else
				{
					// The interval has no own values, so the last value before it applies
					double value = 0;
					if (IsInRange(carry.Value))
						value = (intervalEndUtc - intervalStartUtc).TotalSeconds;

					var newRecord = new TimeValue(intervalStart, value, carry.Flags);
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
			double value = state.InRangeSeconds;

			var newRecord = new TimeValue(intervalStartUtc, value, state.Flags);
			destination.AddOrUpdate(newRecord);
		}
		else if (!state.LastRecord.IsEmpty)
		{
			// If no seconds are covered in this interval but we have a last record, determine the
			// duration of that. A missing last record yields zero duration but the record is still
			// written to preserve the Missing/Incomplete mark.
			double value = 0;
			if (!state.LastRecord.IsMissing && IsInRange(state.LastRecord.Value) && state.IsComplete)
				value = (intervalEndUtc - intervalStartUtc).TotalSeconds;

			var newRecord = new TimeValue(intervalStartUtc, value, state.Flags);
			destination.AddOrUpdate(newRecord);
		}
	}

	/// <summary>
	/// Derives the destination flags purely from the missing counts, because the duration
	/// aggregator aggregates times, not values, and therefore ignores all source flags other than
	/// <see cref="TimeValueFlags.Missing"/>. Any missing record makes the interval incomplete; an
	/// interval whose every counted record is missing (with no valid value carried forward) is
	/// marked missing.
	/// </summary>
	private static void UpdateMissingFlags(State state)
	{
		state.Flags = state.MissingCountInInterval > 0 ? TimeValueFlags.Incomplete : TimeValueFlags.Unrated;
		state.ApplyAllMissingToMissing();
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

	private bool IsInRange(double value) => ValueRanges.Any(r => r.Min <= value && value <= r.Max);
}
