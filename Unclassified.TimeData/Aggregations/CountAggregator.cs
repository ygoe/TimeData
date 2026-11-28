using Unclassified.TimeData.Storage;

namespace Unclassified.TimeData.Aggregations;

/// <summary>
/// Implements an aggregator that counts the number of records in the source series for each interval
/// of the destination series.
/// </summary>
/// <remarks>
/// <para>
/// This aggregator does not consider any records outside the current interval and does not carry a
/// value forward into intervals without their own records.
/// </para>
/// <para>
/// The result is a count, not a value, so the source min/max range is never passed through and all
/// source flags other than <see cref="TimeValueFlags.Missing"/> are ignored, like for
/// <see cref="DurationAggregator"/>. Missing-rated records are not counted; their presence marks the
/// interval <see cref="TimeValueFlags.Incomplete"/>, and if every record in the interval is missing,
/// the resulting record is marked <see cref="TimeValueFlags.Missing"/> to preserve that mark.
/// </para>
/// <para>
/// For intervals without any source records, no record is written to the destination.
/// </para>
/// </remarks>
public class CountAggregator : IntervalAggregator
{
	private class State : AggregatorState
	{
		public int Count;

		public State Clone()
		{
			var clone = new State { Count = Count };
			CopyBaseTo(clone);
			return clone;
		}
	}

	private State state = new();

	/// <inheritdoc/>
	public CountAggregator(TimeSeries source, FixedTimeSeries destination)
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
			// Missing-rated records are not counted, only their presence marks the interval
			if (!records[i].IsMissing)
				state.Count++;
		}
		// Counts are a times-like result: ignore all source flags except Missing
		UpdateMissingFlags(state);

		// Remember the last seen record (within or before the interval)
		state.LastRecord = records.Count > 0 ? records[^1] : TimeValue.Empty;
		LastAddRecordTime = state.LastRecord.Time;   // Accepts any new record for state update if empty
		if (record != default)
			UpdateLastSourceRecordTime(record);

		GenerateValue(state.Clone(), IntervalStartUtc);
	}

	/// <inheritdoc/>
	protected override void Update(TimeValue record)
	{
		state.CountRecord(record);

		// Missing-rated records are not counted, only their presence marks the interval
		if (!record.IsMissing)
			state.Count++;

		UpdateMissingFlags(state);
		LastAddRecordTime = record.Time;
		UpdateLastSourceRecordTime(record);
		state.LastRecord = record;

		GenerateValue(state.Clone(), IntervalStartUtc);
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
			var newRecord = new TimeValue(intervalStartUtc, state.Count, state.Flags);
			destination.AddOrUpdate(newRecord);
		}
		else
		{
			DeleteDestinationRecord(intervalStartUtc);
		}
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
