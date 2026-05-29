using Unclassified.TimeData.Aggregations;
using static Unclassified.TimeData.UnitTests.TestHelper;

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

		f.Step(0, new TimeValue(f.At(0, 6, 0), 1), _ =>
		{
			Assert.AreEqual(f.At(0, 6, 0), aggregator.IntervalStart);
			f.AssertDestEmptyAt(0, 6, 0);
		});
		f.Step(1, new TimeValue(f.At(0, 6, 6), 2), _ =>
		{
			Assert.AreEqual(f.At(0, 6, 0), aggregator.IntervalStart);
			Assert.AreEqual(f.Dest, f.LastEventSender);
			AssertRecordNoTime(new TimeValue(1, TimeValueFlags.Incomplete), f.LastAddedRecord);
			f.AssertDestAt(0, 6, 0, new TimeValue(1, TimeValueFlags.Incomplete));
		});
		f.Step(2, new TimeValue(f.At(0, 7, 0), 3), _ =>
		{
			Assert.AreEqual(f.At(0, 7, 0), aggregator.IntervalStart);
			f.AssertDestAt(0, 6, 0, new TimeValue(1));
			f.AssertDestAt(0, 7, 0, new TimeValue(1, TimeValueFlags.Incomplete));
		});
		f.Step(3, new TimeValue(f.At(0, 7, 30), 4), _ =>
		{
			Assert.AreEqual(f.At(0, 7, 0), aggregator.IntervalStart);
			f.AssertDestAt(0, 6, 0, new TimeValue(1));
			f.AssertDestAt(0, 7, 0, new TimeValue(2, TimeValueFlags.Incomplete));
		});
		f.Step(4, new TimeValue(f.At(0, 8, 0), 5), _ =>
		{
			Assert.AreEqual(f.At(0, 8, 0), aggregator.IntervalStart);
			f.AssertDestAt(0, 6, 0, new TimeValue(1));
			f.AssertDestAt(0, 7, 0, new TimeValue(2));
			f.AssertDestAt(0, 8, 0, new TimeValue(1, TimeValueFlags.Incomplete));
		});
		// step 5: no asserts in original test
		f.Step(5, new TimeValue(f.At(0, 8, 15), 6), _ => { });
		f.Step(6, new TimeValue(f.At(0, 8, 30), 7), _ =>
		{
			Assert.AreEqual(f.At(0, 8, 0), aggregator.IntervalStart);
			f.AssertDestAt(0, 8, 0, new TimeValue(3, TimeValueFlags.Incomplete));
		});
		f.Step(7, new TimeValue(f.At(0, 8, 30), 8), _ =>
		{
			Assert.AreEqual(f.At(0, 8, 0), aggregator.IntervalStart);
			f.AssertDestAt(0, 8, 0, new TimeValue(4, TimeValueFlags.Incomplete));
		});
		f.Step(8, new TimeValue(f.At(0, 8, 15), 9), _ =>
		{
			Assert.AreEqual(f.At(0, 8, 0), aggregator.IntervalStart);
			f.AssertDestAt(0, 8, 0, new TimeValue(4, TimeValueFlags.Incomplete));
		});
		f.Step(9, new TimeValue(f.At(0, 8, 45), 10), _ =>
		{
			Assert.AreEqual(f.At(0, 8, 0), aggregator.IntervalStart);
			f.AssertDestAt(0, 8, 0, new TimeValue(6, TimeValueFlags.Incomplete));
		});
		f.Step(10, new TimeValue(f.At(0, 9, 15), 11), _ =>
		{
			Assert.AreEqual(f.At(0, 9, 0), aggregator.IntervalStart);
			f.AssertDestAt(0, 8, 0, new TimeValue(6));
			f.AssertDestAt(0, 9, 0, new TimeValue(1, TimeValueFlags.Incomplete));
		});
		f.Step(11, new TimeValue(f.At(0, 9, 30), 12), _ =>
		{
			Assert.AreEqual(f.At(0, 9, 0), aggregator.IntervalStart);
			f.AssertDestAt(0, 9, 0, new TimeValue(2, TimeValueFlags.Incomplete));
		});
		f.Step(12, new TimeValue(f.At(0, 13, 30), 13), _ =>
		{
			Assert.AreEqual(f.At(0, 13, 0), aggregator.IntervalStart);
			f.AssertDestAt(0, 9, 0, new TimeValue(2));
			f.AssertDestEmptyAt(0, 10, 0);
			f.AssertDestEmptyAt(0, 11, 0);
			f.AssertDestEmptyAt(0, 12, 0);
			f.AssertDestAt(0, 13, 0, new TimeValue(1, TimeValueFlags.Incomplete));
			f.AssertDestEmptyAt(0, 14, 0);
		});
		f.Step(13, new TimeValue(f.At(0, 14, 0), 14), _ =>
		{
			Assert.AreEqual(f.At(0, 14, 0), aggregator.IntervalStart);
			f.AssertDestEmptyAt(0, 12, 0);
			f.AssertDestAt(0, 13, 0, new TimeValue(1));
			f.AssertDestAt(0, 14, 0, new TimeValue(1, TimeValueFlags.Incomplete));
		});
		f.Step(14, new TimeValue(f.At(0, 10, 12), 15), _ =>
		{
			Assert.AreEqual(f.At(0, 10, 0), aggregator.IntervalStart);
			f.AssertDestAt(0, 10, 0, new TimeValue(3));
			f.AssertDestEmptyAt(0, 11, 0);
			f.AssertDestEmptyAt(0, 12, 0);
			f.AssertDestAt(0, 13, 0, new TimeValue(-2));
		});
		f.Step(15, new TimeValue(f.At(0, 15, 45), 16), _ =>
		{
			Assert.AreEqual(f.At(0, 15, 0), aggregator.IntervalStart);
			f.AssertDestAt(0, 13, 0, new TimeValue(-2));
			f.AssertDestAt(0, 14, 0, new TimeValue(1));
			f.AssertDestAt(0, 15, 0, new TimeValue(2, TimeValueFlags.Incomplete));
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void Aggregate_RecordOlderThanLength_IsIgnored()
	{
		// Minimal scenario: two in-window records to establish a non-zero diff, then a record
		// older than the P1D length window. State must not change.
		using var f = new SeriesFixture();
		using var aggregator = new DifferenceAggregator(f.Source, f.Dest, false, null, null);
		aggregator.Initialize();

		f.Source.AddOrUpdate(new TimeValue(f.At(0, 10, 15), 100));
		f.Source.AddOrUpdate(new TimeValue(f.At(0, 10, 30), 105));
		Assert.AreEqual(f.At(0, 10, 0), aggregator.IntervalStart);
		AssertRecordNoTime(new TimeValue(5, TimeValueFlags.Incomplete), f.GetDestAt(0, 10, 0));

		f.Source.AddOrUpdate(new TimeValue(f.At(-2, 4, 0), 999));

		Assert.AreEqual(f.At(0, 10, 0), aggregator.IntervalStart);
		AssertRecordNoTime(new TimeValue(5, TimeValueFlags.Incomplete), f.GetDestAt(0, 10, 0));
	}

	[TestMethod]
	public void Aggregate_OutOfOrderEarlierTime_UpdatesPastIntervals()
	{
		// Minimal scenario: establish a non-zero diff in 10:00, then add an earlier in-window
		// record at 5:15. Aggregator must rewind IntervalStart to 5:00.
		// Record times are deliberately a few minutes into each hour, NOT on the interval
		// boundary; otherwise the carry-forward of a previous interval's last value into the new
		// interval would not be exercised.
		using var f = new SeriesFixture();
		using var aggregator = new DifferenceAggregator(f.Source, f.Dest, false, null, null);
		aggregator.Initialize();

		f.Source.AddOrUpdate(new TimeValue(f.At(0, 10, 15), 100));
		f.Source.AddOrUpdate(new TimeValue(f.At(0, 10, 30), 105));
		Assert.AreEqual(f.At(0, 10, 0), aggregator.IntervalStart);

		f.Source.AddOrUpdate(new TimeValue(f.At(0, 5, 15), 50));

		Assert.AreEqual(f.At(0, 5, 0), aggregator.IntervalStart);
		// 5:00 stays empty: only one record at 5:15, can't compute a diff from one value.
		// 6:00 to 9:00 stay empty: Difference does not forward-fill.
		f.AssertDestEmptyAt(0, 5, 0);
		f.AssertDestEmptyAt(0, 6, 0);
		f.AssertDestEmptyAt(0, 7, 0);
		f.AssertDestEmptyAt(0, 8, 0);
		f.AssertDestEmptyAt(0, 9, 0);
		// 10:00 is RECOMPUTED: a Difference interval's start value is the last source record from
		// before the interval (or the first in-interval record if no earlier one exists). The
		// rewind made (5:15, 50) the new "last before 10:00", so 10:00's diff becomes
		// (10:30 value 105) - 50 = 55, not the original 105 - 100 = 5.
		AssertRecordNoTime(new TimeValue(55, TimeValueFlags.Incomplete), f.GetDestAt(0, 10, 0));
	}

	[TestMethod]
	public void AggregateWithMissing()
	{
		using var f = new SeriesFixture();
		using var aggregator = new DifferenceAggregator(f.Source, f.Dest, false, null, null);
		aggregator.Initialize();

		f.Step(0, new TimeValue(f.At(0, 6, 0), 1), _ =>
		{
			Assert.AreEqual(f.At(0, 6, 0), aggregator.IntervalStart);
			f.AssertDestEmptyAt(0, 6, 0);
		});
		f.Step(1, new TimeValue(f.At(0, 6, 6), 2, TimeValueFlags.Missing), _ =>
		{
			Assert.AreEqual(f.At(0, 6, 0), aggregator.IntervalStart);
			f.AssertDestEmptyAt(0, 6, 0);
		});
		f.Step(2, new TimeValue(f.At(0, 6, 30), 3), _ =>
		{
			Assert.AreEqual(f.At(0, 6, 0), aggregator.IntervalStart);
			f.AssertDestEmptyAt(0, 6, 0);
		});
		f.Step(3, new TimeValue(f.At(0, 6, 45), 3), _ =>
		{
			Assert.AreEqual(f.At(0, 6, 0), aggregator.IntervalStart);
			f.AssertDestAt(0, 6, 0, new TimeValue(0, TimeValueFlags.Incomplete));
		});
		f.Step(4, new TimeValue(f.At(0, 7, 30), 4), _ =>
		{
			Assert.AreEqual(f.At(0, 7, 0), aggregator.IntervalStart);
			f.AssertDestAt(0, 6, 0, new TimeValue(0, TimeValueFlags.Incomplete));
			f.AssertDestAt(0, 7, 0, new TimeValue(1, TimeValueFlags.Incomplete));
		});
		f.Step(5, new TimeValue(f.At(0, 8, 0), 5, TimeValueFlags.Missing), _ =>
		{
			Assert.AreEqual(f.At(0, 8, 0), aggregator.IntervalStart);
			f.AssertDestAt(0, 7, 0, new TimeValue(1));
			f.AssertDestEmptyAt(0, 8, 0);
		});
		f.Step(6, new TimeValue(f.At(0, 8, 15), 6), _ =>
		{
			Assert.AreEqual(f.At(0, 8, 0), aggregator.IntervalStart);
			f.AssertDestEmptyAt(0, 8, 0);
		});
		f.Step(7, new TimeValue(f.At(0, 8, 45), 10, TimeValueFlags.Missing), _ =>
		{
			Assert.AreEqual(f.At(0, 8, 0), aggregator.IntervalStart);
			f.AssertDestEmptyAt(0, 8, 0);
		});
		f.Step(8, new TimeValue(f.At(0, 10, 15), 11), _ =>
		{
			Assert.AreEqual(f.At(0, 10, 0), aggregator.IntervalStart);
			f.AssertDestEmptyAt(0, 8, 0);
			f.AssertDestEmptyAt(0, 9, 0);
			f.AssertDestEmptyAt(0, 10, 0);
		});
		f.Step(9, new TimeValue(f.At(0, 10, 20), 11), step =>
		{
			Assert.AreEqual(f.At(0, 10, 0), aggregator.IntervalStart);
			f.AssertDestAt(0, 10, 0, new TimeValue(0, TimeValueFlags.Incomplete));

			// Simulate delay and finish current interval as the next one starts
			aggregator.FinishInterval(f.At(0, 11, 0));

			// TODO: First clean up TimeValueFlags, then aggregator, then this test
			//f.AssertDestAt(0, 10, 0, new TimeValue(0, TimeValueFlags.Incomplete));
		});
		f.Step(10, new TimeValue(f.At(0, 11, 0), 12, TimeValueFlags.Missing), _ =>
		{
			Assert.AreEqual(f.At(0, 11, 0), aggregator.IntervalStart);
			f.AssertDestEmptyAt(0, 11, 0);
		});
		f.Step(11, new TimeValue(f.At(0, 13, 0), 13), _ =>
		{
			Assert.AreEqual(f.At(0, 13, 0), aggregator.IntervalStart);
			f.AssertDestEmptyAt(0, 11, 0);
			f.AssertDestEmptyAt(0, 12, 0);
			f.AssertDestEmptyAt(0, 13, 0);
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

		f.Step(0, new TimeValue(f.At(0, 6, 0), 1), _ =>
			f.AssertDestAtWithMinMax(0, 6, 0, new TimeValue(1, 1, 1, TimeValueFlags.Incomplete)));
		f.Step(1, new TimeValue(f.At(0, 6, 6), 1, TimeValueFlags.Good), _ =>
			f.AssertDestAtWithMinMax(0, 6, 0, new TimeValue(1, 1, 1, TimeValueFlags.Good | TimeValueFlags.Incomplete)));
		f.Step(2, new TimeValue(f.At(0, 6, 12), 1, TimeValueFlags.Missing), _ =>
			f.AssertDestAtWithMinMax(0, 6, 0, new TimeValue(1, 1, 1, TimeValueFlags.Good | TimeValueFlags.Incomplete)));
		f.Step(3, new TimeValue(f.At(0, 6, 30), 1, TimeValueFlags.Error), _ =>
			f.AssertDestAtWithMinMax(0, 6, 0, new TimeValue(1, 1, 1, TimeValueFlags.Error | TimeValueFlags.Incomplete)));
		f.Step(4, new TimeValue(f.At(0, 6, 45), 1, TimeValueFlags.Warning), _ =>
			f.AssertDestAtWithMinMax(0, 6, 0, new TimeValue(1, 1, 1, TimeValueFlags.Error | TimeValueFlags.Incomplete)));
		f.Step(5, new TimeValue(f.At(0, 7, 10), 1), _ =>
		{
			f.AssertDestAtWithMinMax(0, 6, 0, new TimeValue(1, 1, 1, TimeValueFlags.Error | TimeValueFlags.Incomplete));
			f.AssertDestAtWithMinMax(0, 7, 0, new TimeValue(1, 1, 1, TimeValueFlags.Warning | TimeValueFlags.Incomplete));
		});
		f.Step(6, new TimeValue(f.At(0, 7, 20), 1, TimeValueFlags.Incomplete), _ =>
			f.AssertDestAtWithMinMax(0, 7, 0, new TimeValue(1, 1, 1, TimeValueFlags.Warning | TimeValueFlags.Incomplete)));
		f.Step(7, new TimeValue(f.At(0, 7, 30), 1), _ =>
			f.AssertDestAtWithMinMax(0, 7, 0, new TimeValue(1, 1, 1, TimeValueFlags.Warning | TimeValueFlags.Incomplete)));
		f.Step(8, new TimeValue(f.At(0, 8, 0), 1), _ =>
		{
			f.AssertDestAtWithMinMax(0, 7, 0, new TimeValue(1, 1, 1, TimeValueFlags.Warning | TimeValueFlags.Incomplete));
			f.AssertDestAtWithMinMax(0, 8, 0, new TimeValue(1, 1, 1, TimeValueFlags.Incomplete));
		});
		f.Step(9, new TimeValue(f.At(0, 8, 10), 1, TimeValueFlags.Implausible), _ =>
			f.AssertDestAtWithMinMax(0, 8, 0, new TimeValue(1, 1, 1, TimeValueFlags.Implausible | TimeValueFlags.Incomplete)));
		f.Step(10, new TimeValue(f.At(0, 10, 15), 1), _ =>
		{
			f.AssertDestAtWithMinMax(0, 8, 0, new TimeValue(1, 1, 1, TimeValueFlags.Implausible));
			f.AssertDestAtWithMinMax(0, 9, 0, new TimeValue(1, 1, 1, TimeValueFlags.Implausible));
			f.AssertDestAtWithMinMax(0, 10, 0, new TimeValue(1, 1, 1, TimeValueFlags.Implausible | TimeValueFlags.Incomplete));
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

		using var aggregator = new DifferenceAggregator(f.Source, f.Dest, false, null, null);
		aggregator.Initialize();

		foreach (var record in records)
		{
			aggregator.Add(record);
		}

		Assert.IsTrue(f.GetDestAt(0, 1, 0).IsEmpty);
		AssertRecordNoTime(new TimeValue(1), f.GetDestAt(0, 2, 0));
		Assert.IsTrue(f.GetDestAt(0, 3, 0).IsEmpty);
		Assert.IsTrue(f.GetDestAt(0, 4, 0).IsEmpty);
		Assert.IsTrue(f.GetDestAt(0, 5, 0).IsEmpty);
		AssertRecordNoTime(new TimeValue(-16), f.GetDestAt(0, 6, 0));
		AssertRecordNoTime(new TimeValue(2), f.GetDestAt(0, 7, 0));
		AssertRecordNoTime(new TimeValue(6), f.GetDestAt(0, 8, 0));
		AssertRecordNoTime(new TimeValue(2), f.GetDestAt(0, 9, 0));
		AssertRecordNoTime(new TimeValue(3), f.GetDestAt(0, 10, 0));
		Assert.IsTrue(f.GetDestAt(0, 11, 0).IsEmpty);
		Assert.IsTrue(f.GetDestAt(0, 12, 0).IsEmpty);
		AssertRecordNoTime(new TimeValue(-2), f.GetDestAt(0, 13, 0));
		AssertRecordNoTime(new TimeValue(1), f.GetDestAt(0, 14, 0));
		AssertRecordNoTime(new TimeValue(2, TimeValueFlags.Incomplete), f.GetDestAt(0, 15, 0));
	}
}
