namespace Unclassified.TimeData.Aggregations;

/// <summary>
/// Base class for the per-interval state of an aggregator. It holds the data that is common to all
/// aggregators and the boilerplate operations on it. Derived classes add their aggregation-specific
/// accumulators (like a running sum, min/max or difference) and implement cloning by copying their
/// own fields and then calling <see cref="CopyBaseTo"/>.
/// </summary>
public abstract class AggregatorState
{
	/// <summary>
	/// The accumulated flags of the records in the interval.
	/// </summary>
	public TimeValueFlags Flags;

	/// <summary>
	/// The last record seen so far, either within the interval or carried forward from before it.
	/// </summary>
	public TimeValue LastRecord = TimeValue.Empty;

	/// <summary>
	/// Indicates whether the interval is complete, i.e. its time has passed or a later record
	/// exists so the whole interval time can be considered.
	/// </summary>
	public bool IsComplete;

	/// <summary>
	/// The number of records counted for the interval (see <see cref="CountRecord"/>).
	/// </summary>
	public int TotalCountInInterval;

	/// <summary>
	/// The number of missing-rated records counted for the interval (see <see cref="CountRecord"/>).
	/// </summary>
	public int MissingCountInInterval;

	/// <summary>
	/// Counts a source record toward the interval's total and missing counts. The carried-forward
	/// last record of the previous interval should also be counted where it is considered, so that
	/// <see cref="ApplyAllMissingToMissing"/> can tell a missing carry-forward apart from a valid
	/// one.
	/// </summary>
	/// <param name="record">The source record to count.</param>
	public void CountRecord(TimeValue record)
	{
		TotalCountInInterval++;
		if (record.IsMissing)
			MissingCountInInterval++;
	}

	/// <summary>
	/// Removes a carried-forward previous record from the counts when a new record arrives exactly
	/// at the interval start and thus supersedes it. The carried record then covers no time in the
	/// interval, so it must no longer block <see cref="ApplyAllMissingToMissing"/>. This happens
	/// when an interval was preliminarily filled (e.g. via <see cref="Aggregator.FinishInterval"/>)
	/// before its own first record arrived.
	/// </summary>
	/// <param name="intervalStartUtc">The start time of the current interval, in UTC.</param>
	/// <param name="newRecordTime">The time of the arriving record, in UTC.</param>
	/// <remarks>
	/// Must be called while <see cref="LastRecord"/> still refers to the carried record,
	/// i.e. before it is replaced with the arriving record.
	/// </remarks>
	public void UncountSupersededCarryForward(DateTime intervalStartUtc, DateTime newRecordTime)
	{
		if (newRecordTime == intervalStartUtc &&
			!LastRecord.IsEmpty &&
			LastRecord.Time < intervalStartUtc)
		{
			TotalCountInInterval--;
			if (LastRecord.IsMissing)
				MissingCountInInterval--;
		}
	}

	/// <summary>
	/// If every counted record in the interval is missing (and no real rating is present) and no
	/// valid value carries forward from a previous interval, i.e. there is no valid source value
	/// covering any part of the interval, then marks the whole aggregated record as
	/// <see cref="TimeValueFlags.Missing"/> to preserve that mark.
	/// </summary>
	/// <remarks>
	/// Counting the carried-forward record (see <see cref="CountRecord"/>) is what makes the
	/// carry-forward case fall out of the equality test: a valid carried record raises the total
	/// count without the missing count, so the equality no longer holds. The
	/// <c>Flags == Incomplete</c> test ensures there is at least one missing record and no
	/// Good/Warning/Error rating present.
	/// </remarks>
	public void ApplyAllMissingToMissing()
	{
		if (MissingCountInInterval == TotalCountInInterval &&
			Flags == TimeValueFlags.Incomplete)
		{
			Flags = TimeValueFlags.Missing;
		}
	}

	/// <summary>
	/// Copies the shared base fields into a derived clone. Derived <c>Clone</c> implementations
	/// copy their own fields and then call this method.
	/// </summary>
	/// <param name="target">The clone to copy the base fields into.</param>
	protected void CopyBaseTo(AggregatorState target)
	{
		target.Flags = Flags;
		target.LastRecord = LastRecord;
		target.IsComplete = IsComplete;
		target.TotalCountInInterval = TotalCountInInterval;
		target.MissingCountInInterval = MissingCountInInterval;
	}
}
