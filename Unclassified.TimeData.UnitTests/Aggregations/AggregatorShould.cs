using Unclassified.TimeData.Aggregations;
using Unclassified.TimeData.UnitTests.Helpers;

namespace Unclassified.TimeData.UnitTests.Aggregations;

[TestClass]
public class AggregatorShould
{
	/// <summary>
	/// Tests for how the abstract <see cref="Aggregator"/> base class reacts when the current last
	/// source record is deleted while the aggregator stays connected (the only supported way to remove
	/// source data; offline deletions are unsupported and need <see cref="Aggregator.Recalculate"/>). A
	/// single concrete implementation is enough to exercise it; <see cref="AverageAggregator"/> is used
	/// because it is the most common downsampling case and the only one that emits distinct min/max
	/// values.
	/// </summary>
	[TestMethod]
	public void TrimOrphanedDestinationRecordsWhenLastSourceRecordDeleted()
	{
		// Two source records far apart leave carry-forward fill in the destination intervals
		// between them. Deleting the later source record while connected orphans that fill (it only
		// existed because of the deleted record), so the aggregator must remove every destination
		// record beyond the new last source record. This is the live counterpart of the unsupported
		// offline deletion that Initialize deliberately does not clean up.

		using var f = new SeriesFixture();
		using var aggregator = new AverageAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.AddSourceRecord("6:00", 10);
		f.AddSourceRecord("9:00", 50);

		// Pre-state: the gap between the two records is filled, and 9:00 holds the later record.
		f.AssertDestAtWithMinMax("6:00", 10, 10, 10);
		f.AssertDestAtWithMinMax("7:00", 10, 10, 10);
		f.AssertDestAtWithMinMax("8:00", 10, 10, 10);
		Assert.IsFalse(f.GetDestAt("9:00").IsEmpty, "expected a destination record at 9:00 before the deletion");

		// Delete the last source record while the aggregator is connected (fires RecordAdded).
		f.Source.AddOrUpdate(TimeValue.EmptyFor(f.At("9:00")));

		// Everything beyond the new last source record (6:00) is trimmed as orphaned...
		f.AssertDestEmptyAt("7:00");
		f.AssertDestEmptyAt("8:00");
		f.AssertDestEmptyAt("9:00");
		// ...while the surviving source record's interval is kept.
		f.AssertDestAtWithMinMax("6:00", 10, 10, 10);
	}

	/// <summary>
	/// Covers the <c>rating == Missing</c> branch of <see cref="Aggregator.UpdateFlags"/>: when an
	/// interval starts out all-missing, its accumulated rating becomes Missing; a later non-missing
	/// rated record in the same interval then lowers the rating to that record's rating and flags
	/// the interval Incomplete. The branch needs two merges within one interval, so the
	/// per-aggregator value/flag tests (whose rated record always opens a new interval) don't reach
	/// it. A single concrete implementation (<see cref="MaximumAggregator"/>) is enough to exercise
	/// this shared base-class logic.
	/// </summary>
	[TestMethod]
	public void LowerMissingRatingWhenLaterRecordIsRated()
	{
		using var f = new SeriesFixture();
		using var aggregator = new MaximumAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		// The interval [6:00, 7:00) starts all-missing, so the accumulated rating becomes Missing.
		f.Step(1, "6:00", 0, TimeValueFlags.Missing, _ =>
		{
			f.AssertDestMissingAt("6:00");
		});
		// A rated record arrives within the same interval (an Update, not a new interval), so the
		// Missing rating is replaced by the record's Good rating and the interval is Incomplete.
		f.Step(2, "6:30", 10, TimeValueFlags.Good, _ =>
		{
			f.AssertDestAt("6:00", 10, TimeValueFlags.Good | TimeValueFlags.Incomplete);
		});

		f.AssertAllStepsPassed();
	}
}
