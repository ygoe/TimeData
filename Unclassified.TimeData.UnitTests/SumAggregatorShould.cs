using Unclassified.TimeData.Aggregations;
using static Unclassified.TimeData.UnitTests.TestHelper;

namespace Unclassified.TimeData.UnitTests;

[TestClass]
public class SumAggregatorShould
{
	[TestMethod]
	public void Aggregate()
	{
		using var f = new SeriesFixture();

		using var aggregator = new SumAggregator(f.Source, f.Dest);
		aggregator.Initialize();
		f.CaptureDestEvents();

		f.Step(0, new TimeValue(f.At(0, 6, 0), 1), _ =>
		{
			Assert.AreEqual(f.At(0, 6, 0), aggregator.IntervalStart);
			Assert.AreEqual(f.Dest, f.LastEventSender);
			AssertRecordNoTime(new TimeValue(1, TimeValueFlags.Incomplete), f.LastAddedRecord);
			f.AssertDestAt(0, 6, 0, new TimeValue(1, TimeValueFlags.Incomplete));
		});
		f.Step(1, new TimeValue(f.At(0, 6, 6), 2), _ =>
		{
			Assert.AreEqual(f.At(0, 6, 0), aggregator.IntervalStart);
			AssertRecordNoTime(new TimeValue(3, TimeValueFlags.Incomplete), f.LastAddedRecord);
			f.AssertDestAt(0, 6, 0, new TimeValue(3, TimeValueFlags.Incomplete));
		});
		f.Step(2, new TimeValue(f.At(0, 7, 0), 3), _ =>
		{
			Assert.AreEqual(f.At(0, 7, 0), aggregator.IntervalStart);
			f.AssertDestAt(0, 6, 0, new TimeValue(3));
			f.AssertDestAt(0, 7, 0, new TimeValue(3, TimeValueFlags.Incomplete));
		});
		f.Step(3, new TimeValue(f.At(0, 7, 30), 4), _ =>
		{
			Assert.AreEqual(f.At(0, 7, 0), aggregator.IntervalStart);
			f.AssertDestAt(0, 6, 0, new TimeValue(3));
			f.AssertDestAt(0, 7, 0, new TimeValue(7, TimeValueFlags.Incomplete));
		});
		f.Step(4, new TimeValue(f.At(0, 8, 0), 5), _ =>
		{
			Assert.AreEqual(f.At(0, 8, 0), aggregator.IntervalStart);
			f.AssertDestAt(0, 6, 0, new TimeValue(3));
			f.AssertDestAt(0, 7, 0, new TimeValue(7));
			f.AssertDestAt(0, 8, 0, new TimeValue(5, TimeValueFlags.Incomplete));
		});
		// step 5: no asserts in original test
		f.Step(5, new TimeValue(f.At(0, 8, 15), 6), _ => { });
		f.Step(6, new TimeValue(f.At(0, 8, 30), 7), _ =>
		{
			Assert.AreEqual(f.At(0, 8, 0), aggregator.IntervalStart);
			f.AssertDestAt(0, 8, 0, new TimeValue(18, TimeValueFlags.Incomplete));
		});
		f.Step(7, new TimeValue(f.At(0, 8, 30), 8), _ =>
		{
			Assert.AreEqual(f.At(0, 8, 0), aggregator.IntervalStart);
			f.AssertDestAt(0, 8, 0, new TimeValue(19, TimeValueFlags.Incomplete));
		});
		f.Step(8, new TimeValue(f.At(0, 8, 15), 9), _ =>
		{
			Assert.AreEqual(f.At(0, 8, 0), aggregator.IntervalStart);
			f.AssertDestAt(0, 8, 0, new TimeValue(22, TimeValueFlags.Incomplete));
		});
		f.Step(9, new TimeValue(f.At(0, 8, 45), 10), _ =>
		{
			Assert.AreEqual(f.At(0, 8, 0), aggregator.IntervalStart);
			f.AssertDestAt(0, 8, 0, new TimeValue(32, TimeValueFlags.Incomplete));
		});
		f.Step(10, new TimeValue(f.At(0, 9, 15), 11), _ =>
		{
			Assert.AreEqual(f.At(0, 9, 0), aggregator.IntervalStart);
			f.AssertDestAt(0, 8, 0, new TimeValue(32));
			f.AssertDestAt(0, 9, 0, new TimeValue(11, TimeValueFlags.Incomplete));
		});
		f.Step(11, new TimeValue(f.At(0, 9, 30), 12), _ =>
		{
			Assert.AreEqual(f.At(0, 9, 0), aggregator.IntervalStart);
			f.AssertDestAt(0, 9, 0, new TimeValue(23, TimeValueFlags.Incomplete));
		});
		f.Step(12, new TimeValue(f.At(0, 13, 30), 13), _ =>
		{
			Assert.AreEqual(f.At(0, 13, 0), aggregator.IntervalStart);
			f.AssertDestAt(0, 9, 0, new TimeValue(23));
			f.AssertDestEmptyAt(0, 10, 0);
			f.AssertDestEmptyAt(0, 11, 0);
			f.AssertDestEmptyAt(0, 12, 0);
			f.AssertDestAt(0, 13, 0, new TimeValue(13, TimeValueFlags.Incomplete));
			f.AssertDestEmptyAt(0, 14, 0);
		});
		f.Step(13, new TimeValue(f.At(0, 14, 0), 14), _ =>
		{
			Assert.AreEqual(f.At(0, 14, 0), aggregator.IntervalStart);
			f.AssertDestEmptyAt(0, 12, 0);
			f.AssertDestAt(0, 13, 0, new TimeValue(13));
			f.AssertDestAt(0, 14, 0, new TimeValue(14, TimeValueFlags.Incomplete));
		});
		f.Step(14, new TimeValue(f.At(0, 10, 12), 15), _ =>
		{
			Assert.AreEqual(f.At(0, 10, 0), aggregator.IntervalStart);
			f.AssertDestAt(0, 10, 0, new TimeValue(15));
			f.AssertDestEmptyAt(0, 11, 0);
			f.AssertDestEmptyAt(0, 12, 0);
			f.AssertDestAt(0, 13, 0, new TimeValue(13));
		});
		f.Step(15, new TimeValue(f.At(0, 15, 45), 16), _ =>
		{
			Assert.AreEqual(f.At(0, 15, 0), aggregator.IntervalStart);
			f.AssertDestAt(0, 13, 0, new TimeValue(13));
			f.AssertDestAt(0, 14, 0, new TimeValue(14));
			f.AssertDestAt(0, 15, 0, new TimeValue(16, TimeValueFlags.Incomplete));
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void Aggregate_RecordOlderThanLength_IsIgnored()
	{
		using var f = new SeriesFixture();
		using var aggregator = new SumAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Source.AddOrUpdate(new TimeValue(f.At(0, 10, 15), 5));
		Assert.AreEqual(f.At(0, 10, 0), aggregator.IntervalStart);
		AssertRecordNoTime(new TimeValue(5, TimeValueFlags.Incomplete), f.GetDestAt(0, 10, 0));

		f.Source.AddOrUpdate(new TimeValue(f.At(-2, 4, 0), 99));

		Assert.AreEqual(f.At(0, 10, 0), aggregator.IntervalStart);
		AssertRecordNoTime(new TimeValue(5, TimeValueFlags.Incomplete), f.GetDestAt(0, 10, 0));
	}

	[TestMethod]
	public void Aggregate_OutOfOrderEarlierTime_UpdatesPastIntervals()
	{
		// Establish state at 10:00 with one record, then add an earlier in-window record at 5:15.
		// Aggregator rewinds IntervalStart to 5:00. Intermediate intervals 6:00 to 9:00 stay empty
		// because SumAggregator does not forward-fill.
		// Record times are deliberately a few minutes into each hour, NOT on the interval
		// boundary; otherwise the carry-forward of a previous interval's last value into the new
		// interval would not be exercised.
		using var f = new SeriesFixture();
		using var aggregator = new SumAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Source.AddOrUpdate(new TimeValue(f.At(0, 10, 15), 5));
		Assert.AreEqual(f.At(0, 10, 0), aggregator.IntervalStart);

		f.Source.AddOrUpdate(new TimeValue(f.At(0, 5, 15), 3));

		Assert.AreEqual(f.At(0, 5, 0), aggregator.IntervalStart);
		AssertRecordNoTime(new TimeValue(3), f.GetDestAt(0, 5, 0));
		f.AssertDestEmptyAt(0, 6, 0);
		f.AssertDestEmptyAt(0, 7, 0);
		f.AssertDestEmptyAt(0, 8, 0);
		f.AssertDestEmptyAt(0, 9, 0);
	}

	[TestMethod]
	public void AggregateWithMissing()
	{
		using var f = new SeriesFixture();
		using var aggregator = new SumAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(0, new TimeValue(f.At(0, 6, 0), 1), _ =>
		{
			Assert.AreEqual(f.At(0, 6, 0), aggregator.IntervalStart);
			f.AssertDestAt(0, 6, 0, new TimeValue(1, TimeValueFlags.Incomplete));
		});
		f.Step(1, new TimeValue(f.At(0, 6, 6), 2, TimeValueFlags.Missing), _ =>
		{
			Assert.AreEqual(f.At(0, 6, 0), aggregator.IntervalStart);
			f.AssertDestAt(0, 6, 0, new TimeValue(1, TimeValueFlags.Incomplete));
		});
		f.Step(2, new TimeValue(f.At(0, 6, 30), 3), _ =>
		{
			Assert.AreEqual(f.At(0, 6, 0), aggregator.IntervalStart);
			f.AssertDestAt(0, 6, 0, new TimeValue(4, TimeValueFlags.Incomplete));
		});
		f.Step(3, new TimeValue(f.At(0, 7, 30), 4), _ =>
		{
			Assert.AreEqual(f.At(0, 7, 0), aggregator.IntervalStart);
			f.AssertDestAt(0, 6, 0, new TimeValue(4, TimeValueFlags.Incomplete));
			f.AssertDestAt(0, 7, 0, new TimeValue(4, TimeValueFlags.Incomplete));
		});
		f.Step(4, new TimeValue(f.At(0, 8, 0), 5, TimeValueFlags.Missing), _ =>
		{
			Assert.AreEqual(f.At(0, 8, 0), aggregator.IntervalStart);
			f.AssertDestAt(0, 7, 0, new TimeValue(4));
			f.AssertDestMissingAt(0, 8, 0);
		});
		f.Step(5, new TimeValue(f.At(0, 8, 15), 6), _ =>
		{
			Assert.AreEqual(f.At(0, 8, 0), aggregator.IntervalStart);
			f.AssertDestAt(0, 8, 0, new TimeValue(6, TimeValueFlags.Incomplete));
		});
		f.Step(6, new TimeValue(f.At(0, 8, 45), 7, TimeValueFlags.Missing), _ =>
		{
			Assert.AreEqual(f.At(0, 8, 0), aggregator.IntervalStart);
			f.AssertDestAt(0, 8, 0, new TimeValue(6, TimeValueFlags.Incomplete));
		});
		f.Step(7, new TimeValue(f.At(0, 10, 15), 8), step =>
		{
			Assert.AreEqual(f.At(0, 10, 0), aggregator.IntervalStart);
			f.AssertDestAt(0, 8, 0, new TimeValue(6, TimeValueFlags.Incomplete));
			f.AssertDestEmptyAt(0, 9, 0);
			f.AssertDestAt(0, 10, 0, new TimeValue(8, TimeValueFlags.Incomplete));

			// Simulate delay and finish current interval as the next one starts
			aggregator.FinishInterval(f.At(0, 11, 0));

			f.AssertDestAt(0, 10, 0, new TimeValue(8));
		});
		f.Step(8, new TimeValue(f.At(0, 11, 0), 9, TimeValueFlags.Missing), _ =>
		{
			Assert.AreEqual(f.At(0, 11, 0), aggregator.IntervalStart);
			f.AssertDestMissingAt(0, 11, 0);
		});
		f.Step(9, new TimeValue(f.At(0, 13, 0), 10), _ =>
		{
			Assert.AreEqual(f.At(0, 13, 0), aggregator.IntervalStart);
			f.AssertDestMissingAt(0, 11, 0);
			f.AssertDestEmptyAt(0, 12, 0);
			f.AssertDestAt(0, 13, 0, new TimeValue(10, TimeValueFlags.Incomplete));
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void AggregateWithRatingsAndFlags()
	{
		using var f = new SeriesFixture();
		using var aggregator = new SumAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		// SumAggregator sums values across an interval (skipping Missing). Flag aggregation follows
		// rating-propagation rules: higher-severity rating wins, Incomplete sticks until interval
		// finalizes. Unlike Min/Max/Avg, Sum does NOT forward-fill empty intervals from a previous
		// value, so a gap with no source records stays empty (see step 10 around dest 9:00).
		f.Step(0, new TimeValue(f.At(0, 6, 0), 1), _ =>
			f.AssertDestAt(0, 6, 0, new TimeValue(1, TimeValueFlags.Incomplete)));
		f.Step(1, new TimeValue(f.At(0, 6, 6), 1, TimeValueFlags.Good), _ =>
			f.AssertDestAt(0, 6, 0, new TimeValue(2, TimeValueFlags.Good | TimeValueFlags.Incomplete)));
		f.Step(2, new TimeValue(f.At(0, 6, 12), 1, TimeValueFlags.Missing), _ =>
			// Missing-flagged record is not summed, so value stays 2.
			f.AssertDestAt(0, 6, 0, new TimeValue(2, TimeValueFlags.Good | TimeValueFlags.Incomplete)));
		f.Step(3, new TimeValue(f.At(0, 6, 30), 1, TimeValueFlags.Error), _ =>
			f.AssertDestAt(0, 6, 0, new TimeValue(3, TimeValueFlags.Error | TimeValueFlags.Incomplete)));
		f.Step(4, new TimeValue(f.At(0, 6, 45), 1, TimeValueFlags.Warning), _ =>
			f.AssertDestAt(0, 6, 0, new TimeValue(4, TimeValueFlags.Error | TimeValueFlags.Incomplete)));
		f.Step(5, new TimeValue(f.At(0, 7, 10), 1), _ =>
		{
			f.AssertDestAt(0, 6, 0, new TimeValue(4, TimeValueFlags.Error | TimeValueFlags.Incomplete));
			// New interval 7:00 starts with the new record alone; previous interval's Warning flag
			// belongs only to 6:00.
			f.AssertDestAt(0, 7, 0, new TimeValue(1, TimeValueFlags.Incomplete));
		});
		f.Step(6, new TimeValue(f.At(0, 7, 20), 1, TimeValueFlags.Incomplete), _ =>
			f.AssertDestAt(0, 7, 0, new TimeValue(2, TimeValueFlags.Incomplete)));
		f.Step(7, new TimeValue(f.At(0, 7, 30), 1), _ =>
			f.AssertDestAt(0, 7, 0, new TimeValue(3, TimeValueFlags.Incomplete)));
		f.Step(8, new TimeValue(f.At(0, 8, 0), 1), _ =>
		{
			f.AssertDestAt(0, 7, 0, new TimeValue(3, TimeValueFlags.Incomplete));
			f.AssertDestAt(0, 8, 0, new TimeValue(1, TimeValueFlags.Incomplete));
		});
		f.Step(9, new TimeValue(f.At(0, 8, 10), 1, TimeValueFlags.Implausible), _ =>
			f.AssertDestAt(0, 8, 0, new TimeValue(2, TimeValueFlags.Implausible | TimeValueFlags.Incomplete)));
		f.Step(10, new TimeValue(f.At(0, 10, 15), 1), _ =>
		{
			f.AssertDestAt(0, 8, 0, new TimeValue(2, TimeValueFlags.Implausible));
			// Sum does not forward-fill: the empty 9:00 interval stays empty.
			f.AssertDestEmptyAt(0, 9, 0);
			f.AssertDestAt(0, 10, 0, new TimeValue(1, TimeValueFlags.Incomplete));
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void AggregateExistingData()
	{
		// Records iterated twice (once to seed source, once to feed aggregator post-Initialize),
		// so a local array beats inlining 18 records twice.
		using var f = new SeriesFixture();
		TimeValue[] records =
		[
			new TimeValue(f.At(0,  6,  0),  1),
			new TimeValue(f.At(0,  6,  6),  2),
			new TimeValue(f.At(0,  7,  0),  3),
			new TimeValue(f.At(0,  7, 30),  4),
			new TimeValue(f.At(0,  8,  0),  5),
			new TimeValue(f.At(0,  8, 15),  6),
			new TimeValue(f.At(0,  8, 30),  7),
			new TimeValue(f.At(0,  8, 30),  8),
			new TimeValue(f.At(0,  8, 15),  9),
			new TimeValue(f.At(0,  8, 45), 10),
			new TimeValue(f.At(0,  9, 15), 11),
			new TimeValue(f.At(0,  9, 30), 12),
			new TimeValue(f.At(0, 13, 30), 13),
			new TimeValue(f.At(0, 14,  0), 14),
			new TimeValue(f.At(0, 10, 12), 15),
			new TimeValue(f.At(0, 15, 45), 16),
			new TimeValue(f.At(-2, 4,  0), 17),
			new TimeValue(f.At(0,  2,  0), 18),
		];

		foreach (var record in records)
		{
			f.Source.AddOrUpdate(record);
		}

		using var aggregator = new SumAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		foreach (var record in records)
		{
			aggregator.Add(record);
		}

		// Note: SumAggregator does NOT forward-fill, so intervals with no source records (3 to 5,
		// 11, 12) remain empty. Values reflect the actual sums per interval after both the
		// Initialize replay and the manual aggregator.Add loop (some records are counted twice -
		// once during replay, once via Add - which matches the original test intent for this
		// exercise).
		Assert.IsTrue(f.GetDestAt(0, 1, 0).IsEmpty);
		AssertRecordNoTime(new TimeValue(18), f.GetDestAt(0, 2, 0));
		Assert.IsTrue(f.GetDestAt(0, 3, 0).IsEmpty);
		Assert.IsTrue(f.GetDestAt(0, 4, 0).IsEmpty);
		Assert.IsTrue(f.GetDestAt(0, 5, 0).IsEmpty);
		AssertRecordNoTime(new TimeValue(3), f.GetDestAt(0, 6, 0));
		AssertRecordNoTime(new TimeValue(7), f.GetDestAt(0, 7, 0));
		AssertRecordNoTime(new TimeValue(32), f.GetDestAt(0, 8, 0));
		AssertRecordNoTime(new TimeValue(23), f.GetDestAt(0, 9, 0));
		AssertRecordNoTime(new TimeValue(15), f.GetDestAt(0, 10, 0));
		Assert.IsTrue(f.GetDestAt(0, 11, 0).IsEmpty);
		Assert.IsTrue(f.GetDestAt(0, 12, 0).IsEmpty);
		AssertRecordNoTime(new TimeValue(13), f.GetDestAt(0, 13, 0));
		AssertRecordNoTime(new TimeValue(14), f.GetDestAt(0, 14, 0));
		AssertRecordNoTime(new TimeValue(16, TimeValueFlags.Incomplete), f.GetDestAt(0, 15, 0));
	}
}
