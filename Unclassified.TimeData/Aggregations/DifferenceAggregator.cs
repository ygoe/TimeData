using Unclassified.TimeData.Storage;

namespace Unclassified.TimeData.Aggregations;

/// <summary>
/// Implements an aggregator that calculates the difference of values between records in the source
/// series, accumulating the differences over the interval. Its main use is converting a counter to
/// a consumption.
/// </summary>
/// <remarks>
/// <para>
/// This aggregator considers the last record of the previous interval only as a baseline to
/// calculate the difference to the first in-interval record from; its flags are not considered for
/// the resulting record.
/// </para>
/// <para>
/// If all source records in the interval are <see cref="TimeValueFlags.Missing"/>, the resulting
/// record is also marked as <see cref="TimeValueFlags.Missing"/> to preserve that mark.
/// Other source flags are handled as described for <see cref="Aggregator.UpdateFlags"/> with
/// <c>allRatings</c> set to <see langword="false"/>. See <see cref="SkipMissingRecords"/> notes
/// below for exceptions.
/// </para>
/// <para>
/// The allowed change rate can be limited by setting <see cref="MaxPositiveChangeRate"/> and
/// <see cref="MaxNegativeChangeRate"/> to prevent unrealistic differences from being included in
/// the calculation, which can be caused by reading errors or counter resets. When a change exceeds
/// the allowed rate, it is ignored and not included in the difference calculation; the interval is
/// then marked as <see cref="TimeValueFlags.Incomplete"/> because its value does not include all
/// source changes.
/// </para>
/// <para>
/// By default, any missing-rated records will cause a gap in the difference calculation, so if any
/// reading of a counter is missing, the difference value will not reflect the true change of the
/// counter because of the missing value.
/// </para>
/// <para>
/// Setting <see cref="SkipMissingRecords"/> changes this: missing records are skipped entirely and
/// the difference resumes with the next valid record relative to the last valid record, because the
/// counter keeps counting regardless of whether all values were read successfully. The difference
/// timing accuracy is reduced for the time covered by missing records, which is accepted, and no
/// <see cref="TimeValueFlags.Missing"/> or <see cref="TimeValueFlags.Incomplete"/> flag is set as a
/// consequence of this skipping.
/// </para>
/// </remarks>
public class DifferenceAggregator : IntervalAggregator
{
	private class State : AggregatorState
	{
		public double? Diff;

		// Last non-missing record, the baseline when missing records are skipped
		public TimeValue LastValidRecord = TimeValue.Empty;

		public State Clone()
		{
			var clone = new State { Diff = Diff, LastValidRecord = LastValidRecord };
			CopyBaseTo(clone);
			return clone;
		}
	}

	private State state = new();

	/// <inheritdoc/>
	public DifferenceAggregator(TimeSeries source, FixedTimeSeries destination)
		: base(source, destination)
	{
	}

	/// <summary>
	/// Gets a value indicating whether the differences are negated, i.e. an increase in the source
	/// values results in a negative difference and a decrease results in a positive difference.
	/// This can be used to convert a fill level to a consumption.
	/// </summary>
	public bool NegateDifferences { get; init; }

	/// <summary>
	/// Gets a value indicating whether missing-rated source records are skipped entirely so the
	/// difference spans them, instead of breaking the calculation at the missing value. See the
	/// remarks on <see cref="DifferenceAggregator"/> for details.
	/// </summary>
	public bool SkipMissingRecords { get; init; }

	/// <summary>
	/// Gets the maximum allowed positive change rate in units per second. If a change exceeds this
	/// rate, it is ignored and the interval is marked as <see cref="TimeValueFlags.Incomplete"/>.
	/// </summary>
	public double? MaxPositiveChangeRate { get; init; }

	/// <summary>
	/// Gets the maximum allowed negative change rate in units per second. If a change exceeds this
	/// rate, it is ignored and the interval is marked as <see cref="TimeValueFlags.Incomplete"/>.
	/// </summary>
	public double? MaxNegativeChangeRate { get; init; }

	/// <inheritdoc/>
	/// <remarks>
	/// Needs two records to compute a difference, so an interval without its own records gets no
	/// record.
	/// </remarks>
	protected override bool FillsEmptyIntervals => false;

	/// <inheritdoc/>
	protected override void Start(TimeValue record)
	{
		state = new();

		// The last record before the current interval is used to fill the time before the first
		// record that actually lies inside the interval.
		var records = GetRecords(1, false);
		if (SkipMissingRecords)
		{
			// Baseline skips missing records, so seed from the last valid record before the interval
			state.LastValidRecord = GetLastValidRecordBefore(IntervalStartUtc);
		}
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
			// The previous interval's last record (if any) only serves as a baseline and is not
			// counted or merged into the flags, so only count in-interval records here.
			if (records[i].Time >= IntervalStartUtc &&
				!(SkipMissingRecords && records[i].IsMissing))
			{
				state.CountRecord(records[i]);

				// Missing-rated records have no real value set, don't consider them
				if (!records[i].IsMissing)
				{
					AddToState(state, records[i].Time, records[i].Value);
				}
				UpdateFlags(ref state.Flags, records[i].Flags, allRatings: false);
			}
			state.LastRecord = records[i];
			if (!records[i].IsMissing)
				state.LastValidRecord = records[i];
		}
		// Deviating from the usual flags aggregation, all missing records in the interval
		// (or no record but a missing record from before) makes the aggregated record missing as
		// well to preserve that mark. Testing equality with Incomplete is fine because when all
		// source records are missing, there can be no other rating or flag. A previous interval's
		// last record does not influence the flags of the current interval.
		state.ApplyAllMissingToMissing();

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

	/// <inheritdoc/>
	protected override void Update(TimeValue record)
	{
		// In skip mode a missing record is ignored for value and flags, but bookkeeping still advances
		if (!(SkipMissingRecords && record.IsMissing))
		{
			state.CountRecord(record);

			// Missing-rated records have no real value set, don't consider them
			if (!GetBaseline(state).IsMissing)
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

			UpdateFlags(ref state.Flags, record.Flags, allRatings: false);
			state.ApplyAllMissingToMissing();
		}
		LastAddRecordTime = record.Time;
		UpdateLastSourceRecordTime(record);
		state.LastRecord = record;
		if (!record.IsMissing)
			state.LastValidRecord = record;

		//Log($"Update -> GenerateValue");
		GenerateValue(state.Clone(), IntervalStartUtc, IntervalEndUtc);

		UpdateFollowingIntervals(record);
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

	private void UpdateFollowingIntervals(TimeValue record)
	{
		if (IsLastRecordOfInterval(record) && LastSourceRecordTime >= IntervalEndUtc)
		{
			// The updated record is the last of its interval, and there are more intervals in the
			// source series
			var intervalStart = IntervalEnd;
			var otherState = new State()
			{
				LastRecord = state.LastRecord,
				LastValidRecord = state.LastValidRecord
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
						if (!(SkipMissingRecords && records[i].IsMissing))
						{
							if (!GetBaseline(otherState).IsMissing)
							{
								// Missing-rated records have no real value set, don't consider them
								if (!records[i].IsMissing)
								{
									AddToState(otherState, records[i].Time, records[i].Value);
								}
							}
							UpdateFlags(ref otherState.Flags, records[i].Flags, allRatings: false);
						}
						otherState.LastRecord = records[i];
						if (!records[i].IsMissing)
							otherState.LastValidRecord = records[i];
					}
					// The all-missing-to-Missing preservation from Start() is not needed in this
					// path: ApplyAllMissingToMissing only adjusts the flags when every record is
					// missing, but then no difference is accumulated (Diff stays null) and
					// GenerateValue writes no record at all, so there is nothing to fix up.

					//Log($"UpdateFollowingIntervals (new interval) -> GenerateValue");
					GenerateValue(otherState, intervalStartUtc, intervalEndUtc, forceComplete: nextRecordExists);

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
					LastRecord = otherState.LastRecord,
					LastValidRecord = otherState.LastValidRecord
				};
			}
		}
	}

	private void GenerateValue(State state, DateTime intervalStartUtc, DateTime intervalEndUtc, bool forceComplete = false)
	{
		state.IsComplete |= state.LastRecord.Time < LastSourceRecordTime || forceComplete;

		if (!state.IsComplete)
		{
			// Unfinished intervals are marked provisional to not trigger conditions prematurely
			if (state.Flags != TimeValueFlags.Missing)
				state.Flags |= TimeValueFlags.Provisional;
		}

		if (state.Diff != null)
		{
			var newRecord = new TimeValue(intervalStartUtc, (double)state.Diff, state.Flags);
			Log($"GenerateValue: Writing record: {newRecord}");
			destination.AddOrUpdate(newRecord);
		}
		else
		{
			DeleteDestinationRecord(intervalStartUtc);
		}
	}

	// Diff baseline: the last valid record in skip mode, otherwise the last record
	private TimeValue GetBaseline(State state) =>
		SkipMissingRecords ? state.LastValidRecord : state.LastRecord;

	// Scans back across missing records to find the last valid record before the interval, if any
	private TimeValue GetLastValidRecordBefore(DateTime intervalStartUtc)
	{
		const int batchSize = 16;
		DateTime upTo = intervalStartUtc.AddTicks(-1);
		while (true)
		{
			var batch = source.GetLatest(upTo, batchSize).ToList();
			for (int i = batch.Count - 1; i >= 0; i--)
			{
				if (!batch[i].IsMissing)
					return batch[i];
			}
			if (batch.Count < batchSize)
				return TimeValue.Empty;
			upTo = batch[0].Time.AddTicks(-1);
		}
	}

	private void AddToState(State state, DateTime time, double value)
	{
		var baseline = GetBaseline(state);
		if (!baseline.IsEmpty && !baseline.IsMissing)
		{
			double secondsPassed = (time - baseline.Time).TotalSeconds;
			if (secondsPassed == 0)
				throw new InvalidOperationException("Adding same time to state is not allowed.");

			double valueChange = value - baseline.Value;
			if (NegateDifferences)
				valueChange = -valueChange;
			if (valueChange > 0 && valueChange / secondsPassed > MaxPositiveChangeRate ||
				valueChange < 0 && -valueChange / secondsPassed > MaxNegativeChangeRate)
			{
				// The ignored change is not reflected in the accumulated difference, so the
				// aggregated value does not include all source changes and is incomplete.
				state.Flags |= TimeValueFlags.Incomplete;
				return;
			}

			state.Diff ??= 0;
			state.Diff += valueChange;
		}
	}
}
