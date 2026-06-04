using Unclassified.TimeData.Aggregations;
using Unclassified.TimeData.UnitTests.Helpers;
using static Unclassified.TimeData.UnitTests.Helpers.TestHelper;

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
	[TestMethod]
	public void ReproduceIdenticalResultWhenRecalculatingFromStart()
	{
		// Live-aggregate a few intervals, then recalculate the whole range. A clean full replay
		// must reproduce exactly the same destination it built live (idempotency).
		using var f = new SeriesFixture();
		using var aggregator = new AverageAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.AddSourceRecord("6:15", 10);
		f.AddSourceRecord("6:45", 20);
		f.AddSourceRecord("7:30", 30);
		f.AddSourceRecord("8:00", 40);
		var before = f.Dest.GetRange(f.At("0:00"), DateTime.MaxValue).ToList();

		aggregator.Recalculate(f.At("0:00"));

		var after = f.Dest.GetRange(f.At("0:00"), DateTime.MaxValue).ToList();
		AssertRecordsWithMinMax(before, after);
	}

	[TestMethod]
	public void PreserveEarlierIntervalsWhenRecalculatingFromMidpoint()
	{
		// One record in every interval (dense), so no interval is skipped. Recalculating from a
		// populated middle interval must leave the earlier intervals untouched and regenerate the
		// later ones identically, including the carry-forward read from the 7:15 record that lies
		// just before the recalculation point.
		using var f = new SeriesFixture();
		using var aggregator = new AverageAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.AddSourceRecord("6:15", 10);
		f.AddSourceRecord("7:15", 20);
		f.AddSourceRecord("8:15", 30);
		f.AddSourceRecord("9:15", 40);
		var before = f.Dest.GetRange(f.At("0:00"), DateTime.MaxValue).ToList();

		aggregator.Recalculate(f.At("8:00"));

		var after = f.Dest.GetRange(f.At("0:00"), DateTime.MaxValue).ToList();
		AssertRecordsWithMinMax(before, after);
	}

	[TestMethod]
	public void FloorFromTimeToIntervalStart()
	{
		// 6:00 and 7:00 are finalized intervals. Corrupt both, then recalculate from 7:30. The 7:30
		// point is floored to the 7:00 interval start, so 7:00 is rebuilt while 6:00 (an earlier
		// interval) stays corrupted, proving the floor boundary in both directions.
		using var f = new SeriesFixture();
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

	[TestMethod]
	public void RestoreCorruptedDestinationRecords()
	{
		// Recalculate must recompute from the source, not merely preserve whatever the destination
		// holds. Corrupt two destination records and confirm a full recalculation repairs them.
		using var f = new SeriesFixture();
		using var aggregator = new AverageAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.AddSourceRecord("6:15", 10);
		f.AddSourceRecord("7:15", 20);
		f.AddSourceRecord("8:15", 30);
		var correct = f.Dest.GetRange(f.At("0:00"), DateTime.MaxValue).ToList();

		f.Dest.AddOrUpdate(new TimeValue(f.At("6:00"), 111, 111, 111));
		f.Dest.AddOrUpdate(new TimeValue(f.At("7:00"), 222, 222, 222));

		aggregator.Recalculate(f.At("0:00"));

		var after = f.Dest.GetRange(f.At("0:00"), DateTime.MaxValue).ToList();
		AssertRecordsWithMinMax(correct, after);
	}

	[TestMethod]
	public void RemoveOrphanedDestinationRecordsBeyondSource()
	{
		// Recalculate deletes every destination record from the (floored) point onward before
		// replaying the source. A stray destination record with no source backing must therefore be
		// removed, while the legitimately backed intervals stay correct.
		using var f = new SeriesFixture();
		using var aggregator = new AverageAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.AddSourceRecord("6:15", 10);
		f.AddSourceRecord("7:15", 20);
		f.AddSourceRecord("8:15", 30);
		var correct6 = f.GetDestAt("6:00");

		// A leftover destination record far ahead of any source data (still inside the P1D window)
		f.Dest.AddOrUpdate(new TimeValue(f.At("20:00"), 999, 999, 999));

		aggregator.Recalculate(f.At("0:00"));

		// The orphaned record is gone, the backed interval is rebuilt unchanged.
		f.AssertDestEmptyAt("20:00");
		AssertRecordWithMinMaxNoTime(correct6, f.GetDestAt("6:00"));
	}

	[TestMethod]
	public void RemainLiveReady()
	{
		// Recalculate re-attaches the source event handlers (exactly once) and leaves the in-memory
		// interval state consistent, so a subsequent live record continues aggregation seamlessly.
		using var f = new SeriesFixture();
		using var aggregator = new AverageAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.AddSourceRecord("6:15", 10);
		f.AddSourceRecord("7:15", 20);

		aggregator.Recalculate(f.At("0:00"));

		// A new live record arrives after the recalculation.
		f.AddSourceRecord("8:15", 30);

		// 7:00 got finalized by the new record, 8:00 opened as the current (incomplete) interval.
		var r7 = f.GetDestAt("7:00");
		Assert.IsFalse(r7.IsEmpty, "7:00 should exist");
		Assert.IsFalse(r7.Flags.HasFlag(TimeValueFlags.Incomplete), "7:00 should be finalized");

		var r8 = f.GetDestAt("8:00");
		Assert.IsFalse(r8.IsEmpty, "8:00 should exist");
		Assert.IsTrue(r8.Flags.HasFlag(TimeValueFlags.Incomplete), "8:00 should be incomplete");
	}

	[TestMethod]
	public void DoNothingWhenRecalculatingFromAfterAllData()
	{
		// Recalculating from a point past all data deletes nothing (no destination records at or
		// after it) and replays nothing, leaving the destination as it was.
		using var f = new SeriesFixture();
		using var aggregator = new AverageAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.AddSourceRecord("6:15", 10);
		f.AddSourceRecord("7:15", 20);
		f.AddSourceRecord("8:15", 30);
		var before = f.Dest.GetRange(f.At("0:00"), DateTime.MaxValue).ToList();

		aggregator.Recalculate(f.At("12:00"));

		var after = f.Dest.GetRange(f.At("0:00"), DateTime.MaxValue).ToList();
		AssertRecordsWithMinMax(before, after);
	}

	[TestMethod]
	public void HandleEmptySeries()
	{
		// Recalculating with no source and no destination data must not throw and must leave the
		// destination empty.
		using var f = new SeriesFixture();
		using var aggregator = new AverageAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		aggregator.Recalculate(f.At("6:00"));

		Assert.IsFalse(f.Dest.GetRange(f.At("0:00"), DateTime.MaxValue).Any(), "destination should stay empty");
	}

	[TestMethod]
	[Ignore("Known bug: partial Recalculate does not refill carry-forward intervals skipped between fromTime and the first replayed source record. Remove [Ignore] when fixed.")]
	public void FillSkippedCarryForwardIntervalsOnPartialRecalculate()
	{
		// Live aggregation forward-fills the empty 7:00 and 8:00 intervals with the carried 10 from
		// the 6:15 record (the skip-fill loop in Aggregator.Add runs because an interval is already
		// open). A partial recalculation from 8:00 deletes 8:00 and then replays only records at or
		// after 8:00; the first replayed record (9:30) opens a fresh 9:00 interval with the state
		// reset, so the skip-fill loop never runs and 8:00 is left empty.
		//
		// This test asserts the live-equivalent (filled) result and currently FAILS, documenting the
		// bug. Remove the [Ignore] attribute once Recalculate refills skipped intervals.
		using var f = new SeriesFixture();
		using var aggregator = new AverageAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.AddSourceRecord("6:15", 10);
		f.AddSourceRecord("9:30", 20);

		aggregator.Recalculate(f.At("8:00"));

		f.AssertDestAtWithMinMax("8:00", 10, 10, 10);
	}
}
