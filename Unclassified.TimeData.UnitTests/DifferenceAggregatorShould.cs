using Unclassified.TimeData.Aggregations;
using Unclassified.TimeData.UnitTests.Helpers;
using static Unclassified.TimeData.UnitTests.Helpers.TestHelper;

namespace Unclassified.TimeData.UnitTests;

[TestClass]
public class DifferenceAggregatorShould
{
	[TestMethod]
	public void Aggregate()
	{
		using var f = new SeriesFixture();

		using var aggregator = new DifferenceAggregator(f.Source, f.Dest, false, null, null);
		aggregator.Initialize();
		f.CaptureDestEvents();

		f.Step(0, "6:00", 1, _ =>
		{
			Assert.AreEqual(f.At("6:00"), aggregator.IntervalStart);
			f.AssertDestEmptyAt("6:00");
		});
		f.Step(1, "6:06", 2, _ =>
		{
			Assert.AreEqual(f.At("6:00"), aggregator.IntervalStart);
			Assert.AreEqual(f.Dest, f.LastEventSender);
			AssertRecordNoTime(new TimeValue(1, TimeValueFlags.Incomplete), f.LastAddedRecord);
			f.AssertDestAt("6:00", new TimeValue(1, TimeValueFlags.Incomplete));
		});
		f.Step(2, "7:00", 3, _ =>
		{
			Assert.AreEqual(f.At("7:00"), aggregator.IntervalStart);
			f.AssertDestAt("6:00", new TimeValue(1));
			f.AssertDestAt("7:00", new TimeValue(1, TimeValueFlags.Incomplete));
		});
		f.Step(3, "7:30", 4, _ =>
		{
			Assert.AreEqual(f.At("7:00"), aggregator.IntervalStart);
			f.AssertDestAt("6:00", new TimeValue(1));
			f.AssertDestAt("7:00", new TimeValue(2, TimeValueFlags.Incomplete));
		});
		f.Step(4, "8:00", 5, _ =>
		{
			Assert.AreEqual(f.At("8:00"), aggregator.IntervalStart);
			f.AssertDestAt("6:00", new TimeValue(1));
			f.AssertDestAt("7:00", new TimeValue(2));
			f.AssertDestAt("8:00", new TimeValue(1, TimeValueFlags.Incomplete));
		});
		// step 5: no asserts in original test
		f.Step(5, "8:15", 6, _ => { });
		f.Step(6, "8:30", 7, _ =>
		{
			Assert.AreEqual(f.At("8:00"), aggregator.IntervalStart);
			f.AssertDestAt("8:00", new TimeValue(3, TimeValueFlags.Incomplete));
		});
		f.Step(7, "8:30", 8, _ =>
		{
			Assert.AreEqual(f.At("8:00"), aggregator.IntervalStart);
			f.AssertDestAt("8:00", new TimeValue(4, TimeValueFlags.Incomplete));
		});
		f.Step(8, "8:15", 9, _ =>
		{
			Assert.AreEqual(f.At("8:00"), aggregator.IntervalStart);
			f.AssertDestAt("8:00", new TimeValue(4, TimeValueFlags.Incomplete));
		});
		f.Step(9, "8:45", 10, _ =>
		{
			Assert.AreEqual(f.At("8:00"), aggregator.IntervalStart);
			f.AssertDestAt("8:00", new TimeValue(6, TimeValueFlags.Incomplete));
		});
		f.Step(10, "9:15", 11, _ =>
		{
			Assert.AreEqual(f.At("9:00"), aggregator.IntervalStart);
			f.AssertDestAt("8:00", new TimeValue(6));
			f.AssertDestAt("9:00", new TimeValue(1, TimeValueFlags.Incomplete));
		});
		f.Step(11, "9:30", 12, _ =>
		{
			Assert.AreEqual(f.At("9:00"), aggregator.IntervalStart);
			f.AssertDestAt("9:00", new TimeValue(2, TimeValueFlags.Incomplete));
		});
		f.Step(12, "13:30", 13, _ =>
		{
			Assert.AreEqual(f.At("13:00"), aggregator.IntervalStart);
			f.AssertDestAt("9:00", new TimeValue(2));
			f.AssertDestEmptyAt("10:00");
			f.AssertDestEmptyAt("11:00");
			f.AssertDestEmptyAt("12:00");
			f.AssertDestAt("13:00", new TimeValue(1, TimeValueFlags.Incomplete));
			f.AssertDestEmptyAt("14:00");
		});
		f.Step(13, "14:00", 14, _ =>
		{
			Assert.AreEqual(f.At("14:00"), aggregator.IntervalStart);
			f.AssertDestEmptyAt("12:00");
			f.AssertDestAt("13:00", new TimeValue(1));
			f.AssertDestAt("14:00", new TimeValue(1, TimeValueFlags.Incomplete));
		});
		f.Step(14, "10:12", 15, _ =>
		{
			Assert.AreEqual(f.At("10:00"), aggregator.IntervalStart);
			f.AssertDestAt("10:00", new TimeValue(3));
			f.AssertDestEmptyAt("11:00");
			f.AssertDestEmptyAt("12:00");
			f.AssertDestAt("13:00", new TimeValue(-2));
		});
		f.Step(15, "15:45", 16, _ =>
		{
			Assert.AreEqual(f.At("15:00"), aggregator.IntervalStart);
			f.AssertDestAt("13:00", new TimeValue(-2));
			f.AssertDestAt("14:00", new TimeValue(1));
			f.AssertDestAt("15:00", new TimeValue(2, TimeValueFlags.Incomplete));
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void IgnoreRecordOlderThanLength()
	{
		// Minimal scenario: two in-window records to establish a non-zero diff, then a record
		// older than the P1D length window. State must not change.
		using var f = new SeriesFixture();
		using var aggregator = new DifferenceAggregator(f.Source, f.Dest, false, null, null);
		aggregator.Initialize();

		f.AddSourceRecord("10:15", 100);
		f.AddSourceRecord("10:30", 105);
		Assert.AreEqual(f.At("10:00"), aggregator.IntervalStart);
		AssertRecordNoTime(new TimeValue(5, TimeValueFlags.Incomplete), f.GetDestAt("10:00"));

		f.AddSourceRecord("-2.04:00", 999);

		Assert.AreEqual(f.At("10:00"), aggregator.IntervalStart);
		AssertRecordNoTime(new TimeValue(5, TimeValueFlags.Incomplete), f.GetDestAt("10:00"));
	}

	[TestMethod]
	public void UpdatePastIntervals_WhenOutOfOrderEarlierTime()
	{
		// Minimal scenario: establish a non-zero diff in 10:00, then add an earlier in-window
		// record at 5:15. Aggregator must rewind IntervalStart to 5:00.
		// Record times are deliberately a few minutes into each hour, NOT on the interval
		// boundary; otherwise the carry-forward of a previous interval's last value into the new
		// interval would not be exercised.
		using var f = new SeriesFixture();
		using var aggregator = new DifferenceAggregator(f.Source, f.Dest, false, null, null);
		aggregator.Initialize();

		f.AddSourceRecord("10:15", 100);
		f.AddSourceRecord("10:30", 105);
		Assert.AreEqual(f.At("10:00"), aggregator.IntervalStart);

		f.AddSourceRecord("5:15", 50);

		Assert.AreEqual(f.At("5:00"), aggregator.IntervalStart);
		// 5:00 stays empty: only one record at 5:15, can't compute a diff from one value.
		// 6:00 to 9:00 stay empty: Difference does not forward-fill.
		f.AssertDestEmptyAt("5:00");
		f.AssertDestEmptyAt("6:00");
		f.AssertDestEmptyAt("7:00");
		f.AssertDestEmptyAt("8:00");
		f.AssertDestEmptyAt("9:00");
		// 10:00 is RECOMPUTED: a Difference interval's start value is the last source record from
		// before the interval (or the first in-interval record if no earlier one exists). The
		// rewind made (5:15, 50) the new "last before 10:00", so 10:00's diff becomes
		// (10:30 value 105) - 50 = 55, not the original 105 - 100 = 5.
		AssertRecordNoTime(new TimeValue(55, TimeValueFlags.Incomplete), f.GetDestAt("10:00"));
	}

	[TestMethod]
	public void AggregateWithMissing()
	{
		using var f = new SeriesFixture();
		using var aggregator = new DifferenceAggregator(f.Source, f.Dest, false, null, null);
		aggregator.Initialize();

		f.Step(0, "6:00", 1, _ =>
		{
			Assert.AreEqual(f.At("6:00"), aggregator.IntervalStart);
			f.AssertDestEmptyAt("6:00");
		});
		f.Step(1, "6:06", 2, TimeValueFlags.Missing, _ =>
		{
			Assert.AreEqual(f.At("6:00"), aggregator.IntervalStart);
			f.AssertDestEmptyAt("6:00");
		});
		f.Step(2, "6:30", 3, _ =>
		{
			Assert.AreEqual(f.At("6:00"), aggregator.IntervalStart);
			f.AssertDestEmptyAt("6:00");
		});
		f.Step(3, "6:45", 3, _ =>
		{
			Assert.AreEqual(f.At("6:00"), aggregator.IntervalStart);
			f.AssertDestAt("6:00", new TimeValue(0, TimeValueFlags.Incomplete));
		});
		f.Step(4, "7:30", 4, _ =>
		{
			Assert.AreEqual(f.At("7:00"), aggregator.IntervalStart);
			f.AssertDestAt("6:00", new TimeValue(0, TimeValueFlags.Incomplete));
			f.AssertDestAt("7:00", new TimeValue(1, TimeValueFlags.Incomplete));
		});
		f.Step(5, "8:00", 5, TimeValueFlags.Missing, _ =>
		{
			Assert.AreEqual(f.At("8:00"), aggregator.IntervalStart);
			f.AssertDestAt("7:00", new TimeValue(1));
			f.AssertDestEmptyAt("8:00");
		});
		f.Step(6, "8:15", 6, _ =>
		{
			Assert.AreEqual(f.At("8:00"), aggregator.IntervalStart);
			f.AssertDestEmptyAt("8:00");
		});
		f.Step(7, "8:45", 10, TimeValueFlags.Missing, _ =>
		{
			Assert.AreEqual(f.At("8:00"), aggregator.IntervalStart);
			f.AssertDestEmptyAt("8:00");
		});
		f.Step(8, "10:15", 11, _ =>
		{
			Assert.AreEqual(f.At("10:00"), aggregator.IntervalStart);
			f.AssertDestEmptyAt("8:00");
			f.AssertDestEmptyAt("9:00");
			f.AssertDestEmptyAt("10:00");
		});
		f.Step(9, "10:20", 11, step =>
		{
			Assert.AreEqual(f.At("10:00"), aggregator.IntervalStart);
			f.AssertDestAt("10:00", new TimeValue(0, TimeValueFlags.Incomplete));

			// Simulate delay and finish current interval as the next one starts
			aggregator.FinishInterval(f.At("11:00"));

			// TODO: First clean up TimeValueFlags, then aggregator, then this test
			//f.AssertDestAt("10:00", new TimeValue(0, TimeValueFlags.Incomplete));
		});
		f.Step(10, "11:00", 12, TimeValueFlags.Missing, _ =>
		{
			Assert.AreEqual(f.At("11:00"), aggregator.IntervalStart);
			f.AssertDestEmptyAt("11:00");
		});
		f.Step(11, "13:00", 13, _ =>
		{
			Assert.AreEqual(f.At("13:00"), aggregator.IntervalStart);
			f.AssertDestEmptyAt("11:00");
			f.AssertDestEmptyAt("12:00");
			f.AssertDestEmptyAt("13:00");
		});

		f.AssertAllStepsPassed();
	}

	// TODO: Disabled test below was copied from MinimumAggregatorShould and needs to be adapted for DifferenceAggregator
	//[TestMethod]
	public void AggregateWithRatingsAndFlags()
	{
		using var f = new SeriesFixture();
		using var aggregator = new DifferenceAggregator(f.Source, f.Dest, false, null, null);
		aggregator.Initialize();

		f.Step(0, "6:00", 1, _ =>
			f.AssertDestAtWithMinMax("6:00", new TimeValue(1, 1, 1, TimeValueFlags.Incomplete)));
		f.Step(1, "6:06", 1, TimeValueFlags.Good, _ =>
			f.AssertDestAtWithMinMax("6:00", new TimeValue(1, 1, 1, TimeValueFlags.Good | TimeValueFlags.Incomplete)));
		f.Step(2, "6:12", 1, TimeValueFlags.Missing, _ =>
			f.AssertDestAtWithMinMax("6:00", new TimeValue(1, 1, 1, TimeValueFlags.Good | TimeValueFlags.Incomplete)));
		f.Step(3, "6:30", 1, TimeValueFlags.Error, _ =>
			f.AssertDestAtWithMinMax("6:00", new TimeValue(1, 1, 1, TimeValueFlags.Error | TimeValueFlags.Incomplete)));
		f.Step(4, "6:45", 1, TimeValueFlags.Warning, _ =>
			f.AssertDestAtWithMinMax("6:00", new TimeValue(1, 1, 1, TimeValueFlags.Error | TimeValueFlags.Incomplete)));
		f.Step(5, "7:10", 1, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", new TimeValue(1, 1, 1, TimeValueFlags.Error | TimeValueFlags.Incomplete));
			f.AssertDestAtWithMinMax("7:00", new TimeValue(1, 1, 1, TimeValueFlags.Warning | TimeValueFlags.Incomplete));
		});
		f.Step(6, "7:20", 1, TimeValueFlags.Incomplete, _ =>
			f.AssertDestAtWithMinMax("7:00", new TimeValue(1, 1, 1, TimeValueFlags.Warning | TimeValueFlags.Incomplete)));
		f.Step(7, "7:30", 1, _ =>
			f.AssertDestAtWithMinMax("7:00", new TimeValue(1, 1, 1, TimeValueFlags.Warning | TimeValueFlags.Incomplete)));
		f.Step(8, "8:00", 1, _ =>
		{
			f.AssertDestAtWithMinMax("7:00", new TimeValue(1, 1, 1, TimeValueFlags.Warning | TimeValueFlags.Incomplete));
			f.AssertDestAtWithMinMax("8:00", new TimeValue(1, 1, 1, TimeValueFlags.Incomplete));
		});
		f.Step(9, "8:10", 1, TimeValueFlags.Implausible, _ =>
			f.AssertDestAtWithMinMax("8:00", new TimeValue(1, 1, 1, TimeValueFlags.Implausible | TimeValueFlags.Incomplete)));
		f.Step(10, "10:15", 1, _ =>
		{
			f.AssertDestAtWithMinMax("8:00", new TimeValue(1, 1, 1, TimeValueFlags.Implausible));
			f.AssertDestAtWithMinMax("9:00", new TimeValue(1, 1, 1, TimeValueFlags.Implausible));
			f.AssertDestAtWithMinMax("10:00", new TimeValue(1, 1, 1, TimeValueFlags.Implausible | TimeValueFlags.Incomplete));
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

		using var aggregator = new DifferenceAggregator(f.Source, f.Dest, false, null, null);
		aggregator.Initialize();

		foreach (var record in records)
		{
			aggregator.Add(record);
		}

		Assert.IsTrue(f.GetDestAt("1:00").IsEmpty);
		AssertRecordNoTime(new TimeValue(1), f.GetDestAt("2:00"));
		Assert.IsTrue(f.GetDestAt("3:00").IsEmpty);
		Assert.IsTrue(f.GetDestAt("4:00").IsEmpty);
		Assert.IsTrue(f.GetDestAt("5:00").IsEmpty);
		AssertRecordNoTime(new TimeValue(-16), f.GetDestAt("6:00"));
		AssertRecordNoTime(new TimeValue(2), f.GetDestAt("7:00"));
		AssertRecordNoTime(new TimeValue(6), f.GetDestAt("8:00"));
		AssertRecordNoTime(new TimeValue(2), f.GetDestAt("9:00"));
		AssertRecordNoTime(new TimeValue(3), f.GetDestAt("10:00"));
		Assert.IsTrue(f.GetDestAt("11:00").IsEmpty);
		Assert.IsTrue(f.GetDestAt("12:00").IsEmpty);
		AssertRecordNoTime(new TimeValue(-2), f.GetDestAt("13:00"));
		AssertRecordNoTime(new TimeValue(1), f.GetDestAt("14:00"));
		AssertRecordNoTime(new TimeValue(2, TimeValueFlags.Incomplete), f.GetDestAt("15:00"));
	}
}
