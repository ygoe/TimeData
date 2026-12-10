using Unclassified.TimeData.Aggregations;
using static Unclassified.TimeData.UnitTests.TestSupport.TestHelper;

namespace Unclassified.TimeData.UnitTests.Aggregations;

/// <summary>
/// Tests for the non-virtual <see cref="Aggregator.Recalculate"/> method on the abstract
/// <see cref="Aggregator"/> base class. A single concrete implementation is enough to exercise it;
/// <see cref="AverageAggregator"/> is used because it is the most common downsampling case and the
/// only one that emits distinct min/max values, which makes the assertions richer.
/// </summary>
[TestClass]
public class AggregatorRecalculateShould
{
	/// <summary>
	/// A clean full recalculation must reproduce exactly the same destination the aggregator built
	/// live over the same records (idempotency).
	/// </summary>
	[TestMethod]
	public void ReproduceIdenticalResultWhenRecalculatingFromStart()
	{
		using var f = new SeriesFixture(
			destConfig: SeriesFixture.DefaultHourlyDestConfigWithMinMax());
		using var aggregator = new AverageAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.AddSourceRecord("6:15", 10);
		f.AddSourceRecord("6:45", 20);
		f.AddSourceRecord("7:30", 30);
		f.AddSourceRecord("8:00", 40);
		var before = f.Dest.GetRange(f.Anchor, DateTime.MaxValue).ToList();

		aggregator.Recalculate(f.Anchor);

		var after = f.Dest.GetRange(f.Anchor, DateTime.MaxValue).ToList();
		AssertRecordsWithMinMax(before, after);
	}

	/// <summary>
	/// Recalculating from a populated middle interval regenerates the later intervals identically,
	/// including the carry-forward read from the record just before the recalculation point.
	/// </summary>
	[TestMethod]
	public void RegenerateLaterIntervalsWithCarriedValue()
	{
		using var f = new SeriesFixture(
			destConfig: SeriesFixture.DefaultHourlyDestConfigWithMinMax());
		using var aggregator = new AverageAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.AddSourceRecord("6:15", 10);
		f.AddSourceRecord("7:15", 20);
		f.AddSourceRecord("8:15", 30);
		f.AddSourceRecord("9:15", 40);
		var before = f.Dest.GetRange(f.Anchor, DateTime.MaxValue).ToList();

		aggregator.Recalculate(f.At("8:00"));

		var after = f.Dest.GetRange(f.Anchor, DateTime.MaxValue).ToList();
		AssertRecordsWithMinMax(before, after);
	}

	/// <summary>
	/// The fromTime is floored to its interval start before recalculating: recalculating from a point
	/// inside a later interval rebuilds that interval while an earlier corrupted interval stays
	/// untouched, proving the floor boundary in both directions.
	/// </summary>
	[TestMethod]
	public void FloorFromTimeToIntervalStart()
	{
		using var f = new SeriesFixture(
			destConfig: SeriesFixture.DefaultHourlyDestConfigWithMinMax());
		using var aggregator = new AverageAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.AddSourceRecord("6:15", 10);
		f.AddSourceRecord("7:15", 20);
		f.AddSourceRecord("8:15", 30);
		var correct7 = f.GetDestAt("7:00");

		// Corrupt both intervals directly in the destination (the aggregator listens only to the
		// source, so a direct destination write does not trigger it).
		var bogus6 = new TimeValue(f.At("6:00"), 999, 998, 1000);
		f.Dest.AddOrUpdate(bogus6);
		f.Dest.AddOrUpdate(new TimeValue(f.At("7:00"), 999, 998, 1000));

		aggregator.Recalculate(f.At("7:30"));

		// 7:00 was within the floored range and is restored to its correct value.
		AssertRecordWithMinMaxNoTime(correct7, f.GetDestAt("7:00"));
		// 6:00 is before the floored range and remains corrupted (untouched).
		AssertRecordWithMinMaxNoTime(bogus6, f.GetDestAt("6:00"));
	}

	/// <summary>
	/// Recalculate must recompute from the source, not merely preserve whatever the destination holds:
	/// corrupted destination records are repaired by a full recalculation.
	/// </summary>
	[TestMethod]
	public void RestoreCorruptedDestinationRecords()
	{
		using var f = new SeriesFixture(
			destConfig: SeriesFixture.DefaultHourlyDestConfigWithMinMax());
		using var aggregator = new AverageAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.AddSourceRecord("6:15", 10);
		f.AddSourceRecord("7:15", 20);
		f.AddSourceRecord("8:15", 30);
		var correct = f.Dest.GetRange(f.Anchor, DateTime.MaxValue).ToList();

		f.Dest.AddOrUpdate(new TimeValue(f.At("6:00"), 111, 111, 111));
		f.Dest.AddOrUpdate(new TimeValue(f.At("7:00"), 222, 222, 222));

		aggregator.Recalculate(f.Anchor);

		var after = f.Dest.GetRange(f.Anchor, DateTime.MaxValue).ToList();
		AssertRecordsWithMinMax(correct, after);
	}

	/// <summary>
	/// Recalculate deletes every destination record from the floored point onward before replaying the
	/// source, so a stray record with no source backing is removed while the legitimately backed
	/// intervals stay correct.
	/// </summary>
	[TestMethod]
	public void RemoveOrphanedDestinationRecordsBeyondSource()
	{
		using var f = new SeriesFixture(
			destConfig: SeriesFixture.DefaultHourlyDestConfigWithMinMax());
		using var aggregator = new AverageAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.AddSourceRecord("6:15", 10);
		f.AddSourceRecord("7:15", 20);
		f.AddSourceRecord("8:15", 30);
		var correct6 = f.GetDestAt("6:00");

		// A leftover destination record far ahead of any source data (still inside the P1D window)
		f.Dest.AddOrUpdate(new TimeValue(f.At("20:00"), 999, 999, 999));

		aggregator.Recalculate(f.Anchor);

		// The orphaned record is gone, the backed interval is rebuilt unchanged.
		f.AssertDestEmptyAt("20:00");
		AssertRecordWithMinMaxNoTime(correct6, f.GetDestAt("6:00"));
	}

	/// <summary>
	/// Recalculate re-attaches the source event handlers (exactly once) and leaves the in-memory
	/// interval state consistent, so a subsequent live record continues aggregation seamlessly.
	/// </summary>
	[TestMethod]
	public void RemainLiveReady()
	{
		using var f = new SeriesFixture();
		using var aggregator = new AverageAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.AddSourceRecord("6:15", 10);
		f.AddSourceRecord("7:15", 20);

		aggregator.Recalculate(f.Anchor);

		// A new live record arrives after the recalculation.
		f.AddSourceRecord("8:15", 30);

		// 7:00 got finalized by the new record: 15 minutes of 10 and 45 minutes of 20
		f.AssertDestAt("7:00", 17.5);
		// 8:00 opened as the current interval, so far only covered by the carried 20
		f.AssertDestAt("8:00", 20, TimeValueFlags.Provisional);
	}

	/// <summary>
	/// Recalculating from a point past all data deletes nothing and replays nothing, leaving the
	/// destination as it was.
	/// </summary>
	[TestMethod]
	public void DoNothingWhenRecalculatingFromAfterAllData()
	{
		using var f = new SeriesFixture(
			destConfig: SeriesFixture.DefaultHourlyDestConfigWithMinMax());
		using var aggregator = new AverageAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.AddSourceRecord("6:15", 10);
		f.AddSourceRecord("7:15", 20);
		f.AddSourceRecord("8:15", 30);
		var before = f.Dest.GetRange(f.Anchor, DateTime.MaxValue).ToList();

		aggregator.Recalculate(f.At("12:00"));

		var after = f.Dest.GetRange(f.Anchor, DateTime.MaxValue).ToList();
		AssertRecordsWithMinMax(before, after);
	}

	/// <summary>
	/// Recalculating with no source and no destination data must not throw and must leave the
	/// destination empty.
	/// </summary>
	[TestMethod]
	public void KeepEmptyDestinationEmpty()
	{
		using var f = new SeriesFixture();
		using var aggregator = new AverageAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		aggregator.Recalculate(f.At("6:00"));

		Assert.IsEmpty(f.Dest.GetRange(f.Anchor, DateTime.MaxValue), "destination should stay empty");
	}

	/// <summary>
	/// A partial recalculation must reseed the interval state so the first replayed record runs the
	/// same carry-forward skip-fill path as live aggregation, refilling the deleted empty intervals
	/// with the carried value and matching the live result.
	/// </summary>
	[TestMethod]
	public void FillSkippedCarryForwardIntervalsOnPartialRecalculate()
	{
		using var f = new SeriesFixture(
			destConfig: SeriesFixture.DefaultHourlyDestConfigWithMinMax());
		using var aggregator = new AverageAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.AddSourceRecord("6:15", 10);
		f.AddSourceRecord("9:30", 20);

		aggregator.Recalculate(f.At("8:00"));

		f.AssertDestAtWithMinMax("8:00", 10, 10, 10);
	}
}
