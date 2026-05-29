using Unclassified.TimeData.Aggregations;
using Unclassified.TimeData.UnitTests.Helpers;
using static Unclassified.TimeData.UnitTests.Helpers.TestHelper;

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

		f.Step(0, "6:00", 1, _ =>
		{
			Assert.AreEqual(f.At("6:00"), aggregator.IntervalStart);
			Assert.AreEqual(f.Dest, f.LastEventSender);
			AssertRecordNoTime(new TimeValue(1, TimeValueFlags.Incomplete), f.LastAddedRecord);
			f.AssertDestAt("6:00", new TimeValue(1, TimeValueFlags.Incomplete));
		});
		f.Step(1, "6:06", 2, _ =>
		{
			Assert.AreEqual(f.At("6:00"), aggregator.IntervalStart);
			AssertRecordNoTime(new TimeValue(3, TimeValueFlags.Incomplete), f.LastAddedRecord);
			f.AssertDestAt("6:00", new TimeValue(3, TimeValueFlags.Incomplete));
		});
		f.Step(2, "7:00", 3, _ =>
		{
			Assert.AreEqual(f.At("7:00"), aggregator.IntervalStart);
			f.AssertDestAt("6:00", new TimeValue(3));
			f.AssertDestAt("7:00", new TimeValue(3, TimeValueFlags.Incomplete));
		});
		f.Step(3, "7:30", 4, _ =>
		{
			Assert.AreEqual(f.At("7:00"), aggregator.IntervalStart);
			f.AssertDestAt("6:00", new TimeValue(3));
			f.AssertDestAt("7:00", new TimeValue(7, TimeValueFlags.Incomplete));
		});
		f.Step(4, "8:00", 5, _ =>
		{
			Assert.AreEqual(f.At("8:00"), aggregator.IntervalStart);
			f.AssertDestAt("6:00", new TimeValue(3));
			f.AssertDestAt("7:00", new TimeValue(7));
			f.AssertDestAt("8:00", new TimeValue(5, TimeValueFlags.Incomplete));
		});
		// step 5: no asserts in original test
		f.Step(5, "8:15", 6, _ => { });
		f.Step(6, "8:30", 7, _ =>
		{
			Assert.AreEqual(f.At("8:00"), aggregator.IntervalStart);
			f.AssertDestAt("8:00", new TimeValue(18, TimeValueFlags.Incomplete));
		});
		f.Step(7, "8:30", 8, _ =>
		{
			Assert.AreEqual(f.At("8:00"), aggregator.IntervalStart);
			f.AssertDestAt("8:00", new TimeValue(19, TimeValueFlags.Incomplete));
		});
		f.Step(8, "8:15", 9, _ =>
		{
			Assert.AreEqual(f.At("8:00"), aggregator.IntervalStart);
			f.AssertDestAt("8:00", new TimeValue(22, TimeValueFlags.Incomplete));
		});
		f.Step(9, "8:45", 10, _ =>
		{
			Assert.AreEqual(f.At("8:00"), aggregator.IntervalStart);
			f.AssertDestAt("8:00", new TimeValue(32, TimeValueFlags.Incomplete));
		});
		f.Step(10, "9:15", 11, _ =>
		{
			Assert.AreEqual(f.At("9:00"), aggregator.IntervalStart);
			f.AssertDestAt("8:00", new TimeValue(32));
			f.AssertDestAt("9:00", new TimeValue(11, TimeValueFlags.Incomplete));
		});
		f.Step(11, "9:30", 12, _ =>
		{
			Assert.AreEqual(f.At("9:00"), aggregator.IntervalStart);
			f.AssertDestAt("9:00", new TimeValue(23, TimeValueFlags.Incomplete));
		});
		f.Step(12, "13:30", 13, _ =>
		{
			Assert.AreEqual(f.At("13:00"), aggregator.IntervalStart);
			f.AssertDestAt("9:00", new TimeValue(23));
			f.AssertDestEmptyAt("10:00");
			f.AssertDestEmptyAt("11:00");
			f.AssertDestEmptyAt("12:00");
			f.AssertDestAt("13:00", new TimeValue(13, TimeValueFlags.Incomplete));
			f.AssertDestEmptyAt("14:00");
		});
		f.Step(13, "14:00", 14, _ =>
		{
			Assert.AreEqual(f.At("14:00"), aggregator.IntervalStart);
			f.AssertDestEmptyAt("12:00");
			f.AssertDestAt("13:00", new TimeValue(13));
			f.AssertDestAt("14:00", new TimeValue(14, TimeValueFlags.Incomplete));
		});
		f.Step(14, "10:12", 15, _ =>
		{
			Assert.AreEqual(f.At("10:00"), aggregator.IntervalStart);
			f.AssertDestAt("10:00", new TimeValue(15));
			f.AssertDestEmptyAt("11:00");
			f.AssertDestEmptyAt("12:00");
			f.AssertDestAt("13:00", new TimeValue(13));
		});
		f.Step(15, "15:45", 16, _ =>
		{
			Assert.AreEqual(f.At("15:00"), aggregator.IntervalStart);
			f.AssertDestAt("13:00", new TimeValue(13));
			f.AssertDestAt("14:00", new TimeValue(14));
			f.AssertDestAt("15:00", new TimeValue(16, TimeValueFlags.Incomplete));
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void IgnoreRecordOlderThanLength()
	{
		using var f = new SeriesFixture();
		using var aggregator = new SumAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.AddSourceRecord("10:15", 5);
		Assert.AreEqual(f.At("10:00"), aggregator.IntervalStart);
		AssertRecordNoTime(new TimeValue(5, TimeValueFlags.Incomplete), f.GetDestAt("10:00"));

		f.AddSourceRecord("-2.04:00", 99);

		Assert.AreEqual(f.At("10:00"), aggregator.IntervalStart);
		AssertRecordNoTime(new TimeValue(5, TimeValueFlags.Incomplete), f.GetDestAt("10:00"));
	}

	[TestMethod]
	public void UpdatePastIntervals_WhenOutOfOrderEarlierTime()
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

		f.AddSourceRecord("10:15", 5);
		Assert.AreEqual(f.At("10:00"), aggregator.IntervalStart);

		f.AddSourceRecord("5:15", 3);

		Assert.AreEqual(f.At("5:00"), aggregator.IntervalStart);
		AssertRecordNoTime(new TimeValue(3), f.GetDestAt("5:00"));
		f.AssertDestEmptyAt("6:00");
		f.AssertDestEmptyAt("7:00");
		f.AssertDestEmptyAt("8:00");
		f.AssertDestEmptyAt("9:00");
	}

	[TestMethod]
	public void AggregateWithMissing()
	{
		using var f = new SeriesFixture();
		using var aggregator = new SumAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(0, "6:00", 1, _ =>
		{
			Assert.AreEqual(f.At("6:00"), aggregator.IntervalStart);
			f.AssertDestAt("6:00", new TimeValue(1, TimeValueFlags.Incomplete));
		});
		f.Step(1, "6:06", 2, TimeValueFlags.Missing, _ =>
		{
			Assert.AreEqual(f.At("6:00"), aggregator.IntervalStart);
			f.AssertDestAt("6:00", new TimeValue(1, TimeValueFlags.Incomplete));
		});
		f.Step(2, "6:30", 3, _ =>
		{
			Assert.AreEqual(f.At("6:00"), aggregator.IntervalStart);
			f.AssertDestAt("6:00", new TimeValue(4, TimeValueFlags.Incomplete));
		});
		f.Step(3, "7:30", 4, _ =>
		{
			Assert.AreEqual(f.At("7:00"), aggregator.IntervalStart);
			f.AssertDestAt("6:00", new TimeValue(4, TimeValueFlags.Incomplete));
			f.AssertDestAt("7:00", new TimeValue(4, TimeValueFlags.Incomplete));
		});
		f.Step(4, "8:00", 5, TimeValueFlags.Missing, _ =>
		{
			Assert.AreEqual(f.At("8:00"), aggregator.IntervalStart);
			f.AssertDestAt("7:00", new TimeValue(4));
			f.AssertDestMissingAt("8:00");
		});
		f.Step(5, "8:15", 6, _ =>
		{
			Assert.AreEqual(f.At("8:00"), aggregator.IntervalStart);
			f.AssertDestAt("8:00", new TimeValue(6, TimeValueFlags.Incomplete));
		});
		f.Step(6, "8:45", 7, TimeValueFlags.Missing, _ =>
		{
			Assert.AreEqual(f.At("8:00"), aggregator.IntervalStart);
			f.AssertDestAt("8:00", new TimeValue(6, TimeValueFlags.Incomplete));
		});
		f.Step(7, "10:15", 8, step =>
		{
			Assert.AreEqual(f.At("10:00"), aggregator.IntervalStart);
			f.AssertDestAt("8:00", new TimeValue(6, TimeValueFlags.Incomplete));
			f.AssertDestEmptyAt("9:00");
			f.AssertDestAt("10:00", new TimeValue(8, TimeValueFlags.Incomplete));

			// Simulate delay and finish current interval as the next one starts
			aggregator.FinishInterval(f.At("11:00"));

			f.AssertDestAt("10:00", new TimeValue(8));
		});
		f.Step(8, "11:00", 9, TimeValueFlags.Missing, _ =>
		{
			Assert.AreEqual(f.At("11:00"), aggregator.IntervalStart);
			f.AssertDestMissingAt("11:00");
		});
		f.Step(9, "13:00", 10, _ =>
		{
			Assert.AreEqual(f.At("13:00"), aggregator.IntervalStart);
			f.AssertDestMissingAt("11:00");
			f.AssertDestEmptyAt("12:00");
			f.AssertDestAt("13:00", new TimeValue(10, TimeValueFlags.Incomplete));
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
		f.Step(0, "6:00", 1, _ =>
			f.AssertDestAt("6:00", new TimeValue(1, TimeValueFlags.Incomplete)));
		f.Step(1, "6:06", 1, TimeValueFlags.Good, _ =>
			f.AssertDestAt("6:00", new TimeValue(2, TimeValueFlags.Good | TimeValueFlags.Incomplete)));
		f.Step(2, "6:12", 1, TimeValueFlags.Missing, _ =>
			// Missing-flagged record is not summed, so value stays 2.
			f.AssertDestAt("6:00", new TimeValue(2, TimeValueFlags.Good | TimeValueFlags.Incomplete)));
		f.Step(3, "6:30", 1, TimeValueFlags.Error, _ =>
			f.AssertDestAt("6:00", new TimeValue(3, TimeValueFlags.Error | TimeValueFlags.Incomplete)));
		f.Step(4, "6:45", 1, TimeValueFlags.Warning, _ =>
			f.AssertDestAt("6:00", new TimeValue(4, TimeValueFlags.Error | TimeValueFlags.Incomplete)));
		f.Step(5, "7:10", 1, _ =>
		{
			f.AssertDestAt("6:00", new TimeValue(4, TimeValueFlags.Error | TimeValueFlags.Incomplete));
			// New interval 7:00 starts with the new record alone; previous interval's Warning flag
			// belongs only to 6:00.
			f.AssertDestAt("7:00", new TimeValue(1, TimeValueFlags.Incomplete));
		});
		f.Step(6, "7:20", 1, TimeValueFlags.Incomplete, _ =>
			f.AssertDestAt("7:00", new TimeValue(2, TimeValueFlags.Incomplete)));
		f.Step(7, "7:30", 1, _ =>
			f.AssertDestAt("7:00", new TimeValue(3, TimeValueFlags.Incomplete)));
		f.Step(8, "8:00", 1, _ =>
		{
			f.AssertDestAt("7:00", new TimeValue(3, TimeValueFlags.Incomplete));
			f.AssertDestAt("8:00", new TimeValue(1, TimeValueFlags.Incomplete));
		});
		f.Step(9, "8:10", 1, TimeValueFlags.Implausible, _ =>
			f.AssertDestAt("8:00", new TimeValue(2, TimeValueFlags.Implausible | TimeValueFlags.Incomplete)));
		f.Step(10, "10:15", 1, _ =>
		{
			f.AssertDestAt("8:00", new TimeValue(2, TimeValueFlags.Implausible));
			// Sum does not forward-fill: the empty 9:00 interval stays empty.
			f.AssertDestEmptyAt("9:00");
			f.AssertDestAt("10:00", new TimeValue(1, TimeValueFlags.Incomplete));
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
			new TimeValue(f.At("6:00"),     1),
			new TimeValue(f.At("6:06"),     2),
			new TimeValue(f.At("7:00"),     3),
			new TimeValue(f.At("7:30"),     4),
			new TimeValue(f.At("8:00"),     5),
			new TimeValue(f.At("8:15"),     6),
			new TimeValue(f.At("8:30"),     7),
			new TimeValue(f.At("8:30"),     8),
			new TimeValue(f.At("8:15"),     9),
			new TimeValue(f.At("8:45"),    10),
			new TimeValue(f.At("9:15"),    11),
			new TimeValue(f.At("9:30"),    12),
			new TimeValue(f.At("13:30"),   13),
			new TimeValue(f.At("14:00"),   14),
			new TimeValue(f.At("10:12"),   15),
			new TimeValue(f.At("15:45"),   16),
			new TimeValue(f.At("-2.04:00"), 17),
			new TimeValue(f.At("2:00"),    18),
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
		Assert.IsTrue(f.GetDestAt("1:00").IsEmpty);
		AssertRecordNoTime(new TimeValue(18), f.GetDestAt("2:00"));
		Assert.IsTrue(f.GetDestAt("3:00").IsEmpty);
		Assert.IsTrue(f.GetDestAt("4:00").IsEmpty);
		Assert.IsTrue(f.GetDestAt("5:00").IsEmpty);
		AssertRecordNoTime(new TimeValue(3), f.GetDestAt("6:00"));
		AssertRecordNoTime(new TimeValue(7), f.GetDestAt("7:00"));
		AssertRecordNoTime(new TimeValue(32), f.GetDestAt("8:00"));
		AssertRecordNoTime(new TimeValue(23), f.GetDestAt("9:00"));
		AssertRecordNoTime(new TimeValue(15), f.GetDestAt("10:00"));
		Assert.IsTrue(f.GetDestAt("11:00").IsEmpty);
		Assert.IsTrue(f.GetDestAt("12:00").IsEmpty);
		AssertRecordNoTime(new TimeValue(13), f.GetDestAt("13:00"));
		AssertRecordNoTime(new TimeValue(14), f.GetDestAt("14:00"));
		AssertRecordNoTime(new TimeValue(16, TimeValueFlags.Incomplete), f.GetDestAt("15:00"));
	}
}
