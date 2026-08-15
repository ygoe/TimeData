using Unclassified.TimeData.Aggregations;
using Unclassified.TimeData.Storage;
using Unclassified.TimeData.UnitTests.Helpers;

namespace Unclassified.TimeData.UnitTests.Aggregations;

/// <summary>
/// Tests for other non-virtual methods on the abstract <see cref="Aggregator"/> base class. A
/// single concrete aggregator implementation is enough for each test. Methods tested with multiple
/// test cases go into separate test classes.
/// </summary>
[TestClass]
public class AggregatorShould
{
	/// <summary>
	/// Wiring two aggregators so their destinations feed back into each other's source is a
	/// dependency cycle. It must be refused when the second aggregator goes live in
	/// <see cref="Aggregator.Initialize"/>, before any record propagates through the new edge, rather
	/// than deadlocking or overflowing the stack once data flows.
	/// </summary>
	[TestMethod]
	public void RejectWiringThatFormsADependencyCycleAtInitialize()
	{
		using var tempDir = new TempDirectory();
		var config = SeriesFixture.DefaultHourlyDestConfig();
		using var seriesA = new FileFixedTimeSeries(tempDir.FullName, "A", config);
		using var seriesB = new FileFixedTimeSeries(tempDir.FullName, "B", config);

		using var aggAB = new AverageAggregator(seriesA, seriesB);
		using var aggBA = new AverageAggregator(seriesB, seriesA);

		// A -> B goes live cleanly; B -> A closes the cycle and is refused
		aggAB.Initialize();
		var ex = Assert.ThrowsException<CyclicSeriesDependencyException>(() => aggBA.Initialize());
		CollectionAssert.AreEqual(new[] { seriesB, seriesA, seriesB }, ex.Cycle.ToArray());
	}

	/// <summary>
	/// Deleting the current last source record while the aggregator stays connected (a live
	/// RecordAdded) must trim every destination record beyond the new last source record: the
	/// carry-forward fill there only existed because of the deleted record. This is the live
	/// counterpart of the offline deletion that <see cref="Aggregator.Initialize"/> deliberately
	/// leaves untouched (offline source changes are unsupported and are repaired with
	/// <see cref="Aggregator.Recalculate"/>).
	/// </summary>
	[TestMethod]
	public void TrimOrphanedDestinationRecordsWhenLastSourceRecordDeleted()
	{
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
	/// A record that is older than the current last source record (a deletion or a late correction,
	/// typically arriving as an ascending batch) must be aggregated into its own interval, also when
	/// that interval is more than one interval ahead of the aggregator's current one. The forward
	/// move derives the start of the carry-forward fill from
	/// <see cref="IntervalAggregator.LastSourceRecordTime"/>, which lies after such a record: without
	/// a clamp the interval state ends up beyond the record's own interval and the aggregation
	/// recomputes the wrong one, silently leaving the stale value in place.
	/// </summary>
	[TestMethod]
	public void ApplyBackDatedRecordToItsOwnIntervalAcrossAGap()
	{
		using var f = new SeriesFixture();
		using var aggregator = new MaximumAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		// Two outliers in intervals that are not adjacent, so deleting the second one moves the
		// aggregator state forward across a skipped interval
		f.AddSourceRecord("6:00", 20);
		f.AddSourceRecord("6:30", 999);
		f.AddSourceRecord("8:00", 40);
		f.AddSourceRecord("8:30", 999);
		f.AddSourceRecord("10:00", 30);
		f.AssertDestAt("6:00", 999);
		f.AssertDestAt("8:00", 999);

		// Delete both outliers in ascending time order, as a batch cleanup does
		f.Source.AddOrUpdate(TimeValue.EmptyFor(f.At("6:30")));
		f.Source.AddOrUpdate(TimeValue.EmptyFor(f.At("8:30")));

		f.AssertDestAt("6:00", 20);
		f.AssertDestAt("8:00", 40);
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
		// Missing rating is replaced by the record's Good rating and the interval is Incomplete
		// (and still Provisional because it is not finished yet).
		f.Step(2, "6:30", 10, TimeValueFlags.Good, _ =>
		{
			f.AssertDestAt("6:00", 10, TimeValueFlags.Good | TimeValueFlags.Incomplete | TimeValueFlags.Provisional);
		});

		f.AssertAllStepsPassed();
	}
}
