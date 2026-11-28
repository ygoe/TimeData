using Unclassified.TimeData.Storage;

namespace Unclassified.TimeData.Aggregations;

/// <summary>
/// Implements an aggregator that counts the number of records in the source series whose value
/// differs from the immediately preceding record, for each interval of the destination series.
/// </summary>
/// <remarks>
/// <para>
/// This aggregator considers the last record of the previous interval as a baseline to compare the
/// first in-interval record against, like <see cref="DifferenceAggregator"/>; its flags are not
/// considered for the resulting record. A record repeating the previous value is not counted. The
/// very first record, having no record before it, is not counted as a change either.
/// </para>
/// <para>
/// The result is a count, not a value, so the source min/max range is never passed through and all
/// source flags other than <see cref="TimeValueFlags.Missing"/> are ignored, like for
/// <see cref="DurationAggregator"/>. A missing-rated record has no value to compare, so it is not
/// counted as a change; its presence marks the interval <see cref="TimeValueFlags.Incomplete"/>, and
/// if every record in the interval is missing, the resulting record is marked
/// <see cref="TimeValueFlags.Missing"/> to preserve that mark.
/// </para>
/// <para>
/// Any interval that has source records of its own writes a count, which is zero when no value
/// changed. For intervals without any source records, no record is written to the destination.
/// </para>
/// </remarks>
public class ChangesAggregator : IntervalAggregator
{
	private class State : AggregatorState
	{
		public int Changes;

		public State Clone()
		{
			var clone = new State { Changes = Changes };
			CopyBaseTo(clone);
			return clone;
		}
	}

	private State state = new();

	/// <inheritdoc/>
	public ChangesAggregator(TimeSeries source, FixedTimeSeries destination)
		: base(source, destination)
	{
	}

	/// <inheritdoc/>
	/// <remarks>
	/// Compares against the previous record, so an interval without its own records gets no
	/// record.
	/// </remarks>
	protected override bool FillsEmptyIntervals => false;

	/// <inheritdoc/>
	protected override void Start(TimeValue record)
	{
		state = new();

		// The last record before the current interval is the baseline for the first in-interval change.
		var records = GetRecords(1, false);
		int startIndex = 0;
		if (records.Count >= 2 && records[1].Time == IntervalStartUtc)
		{
			// The first record is the last from the previous interval. The second is exactly on its
			// interval start time, so we only take the previous interval's last record as a baseline
			// and don't count it for the current interval.
			startIndex = 1;
			state.LastRecord = records[0];
		}
		for (int i = startIndex; i < records.Count; i++)
		{
			// The previous interval's last record (if any) only serves as a baseline and is not counted.
			if (records[i].Time >= IntervalStartUtc)
			{
				state.CountRecord(records[i]);

				// Missing-rated records have no value to compare, don't count a change
				if (!records[i].IsMissing)
				{
					AddChange(state, records[i].Value);
				}
			}
			state.LastRecord = records[i];
		}
		// Counts are a times-like result: ignore all source flags except Missing
		UpdateMissingFlags(state);

		// Remember the last seen record (within or before the interval)
		state.LastRecord = records.Count > 0 ? records[^1] : TimeValue.Empty;
		LastAddRecordTime = state.LastRecord.Time;   // Accepts any new record for state update if empty
		if (record != default)
			UpdateLastSourceRecordTime(record);

		GenerateValue(state.Clone(), IntervalStartUtc);

		if (record != default)
			UpdateFollowingIntervals(record);
	}

	/// <inheritdoc/>
	protected override void Update(TimeValue record)
	{
		state.CountRecord(record);

		// Missing-rated records have no value to compare, don't count a change
		if (!record.IsMissing)
		{
			AddChange(state, record.Value);
		}

		UpdateMissingFlags(state);
		LastAddRecordTime = record.Time;
		UpdateLastSourceRecordTime(record);
		state.LastRecord = record;

		GenerateValue(state.Clone(), IntervalStartUtc);

		UpdateFollowingIntervals(record);
	}

	/// <inheritdoc/>
	protected override void Finish()
	{
		if (LastSourceRecordTime < IntervalEndUtc)
		{
			// This is the last interval, there's nothing beyond this
			GenerateValue(state.Clone(), IntervalStartUtc, forceComplete: true);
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
			var otherState = new State()
			{
				LastRecord = state.LastRecord
			};
			while (true)
			{
				var intervalEnd = intervalStart + destination.Config.Interval;
				// In universal time, because the source reads a local time in its own time zone
				var intervalStartUtc = intervalStart;
				destination.AdaptTimeZone(ref intervalStartUtc, useUniversalTime: true);
				var intervalEndUtc = intervalEnd;
				destination.AdaptTimeZone(ref intervalEndUtc, useUniversalTime: true);
				var records = source.GetRange(intervalStartUtc, intervalEndUtc.AddTicks(-1)).ToList();
				bool nextRecordExists = source.GetFirst(intervalEndUtc, 1).Any();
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
				if (records.Count > 0)
				{
					for (int i = 0; i < records.Count; i++)
					{
						otherState.CountRecord(records[i]);

						// Missing-rated records have no value to compare, don't count a change
						if (!records[i].IsMissing)
						{
							AddChange(otherState, records[i].Value);
						}
						otherState.LastRecord = records[i];
					}
					// Counts are a times-like result: ignore all source flags except Missing
					UpdateMissingFlags(otherState);

					GenerateValue(otherState, intervalStartUtc, forceComplete: nextRecordExists);

					// Stop after the first interval that has its own values again, our influence
					// ends there
					break;
				}
				else
				{
					// The interval has no own values
					DeleteDestinationRecord(intervalStartUtc);
				}
				intervalStart = intervalEnd;
				otherState = new()
				{
					LastRecord = otherState.LastRecord
				};
			}
		}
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
			var newRecord = new TimeValue(intervalStartUtc, state.Changes, state.Flags);
			destination.AddOrUpdate(newRecord);
		}
		else
		{
			DeleteDestinationRecord(intervalStartUtc);
		}
	}

	// Counts the record as a change when it has a usable baseline (the previous record) and its value
	// differs from it. A missing or empty baseline cannot establish a change.
	private static void AddChange(State state, double value)
	{
		var baseline = state.LastRecord;
		if (!baseline.IsEmpty && !baseline.IsMissing && value != baseline.Value)
			state.Changes++;
	}

	// Derives the flags purely from the missing counts, because the result is a count, not a value,
	// so all source flags other than Missing are ignored. Any missing record makes the interval
	// incomplete; an interval whose every counted record is missing is marked missing.
	private static void UpdateMissingFlags(State state)
	{
		state.Flags = state.MissingCountInInterval > 0 ? TimeValueFlags.Incomplete : TimeValueFlags.Unrated;
		state.ApplyAllMissingToMissing();
	}
}
