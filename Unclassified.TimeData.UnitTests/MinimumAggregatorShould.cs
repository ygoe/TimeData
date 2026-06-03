using Unclassified.TimeData.Aggregations;
using Unclassified.TimeData.Storage;
using Unclassified.TimeData.UnitTests.Helpers;
using static Unclassified.TimeData.UnitTests.Helpers.TestHelper;

namespace Unclassified.TimeData.UnitTests;

[TestClass]
public class MinimumAggregatorShould
{
	[TestMethod]
	public void AggregateUnratedValues()
	{
		using var f = new SeriesFixture();
		using var aggregator = new MinimumAggregator(f.Source, f.Dest);
		aggregator.Initialize();
		f.CaptureDestEvents();

		f.Step(1, "6:00", 20, _ =>
		{
			Assert.AreEqual(f.At("6:00"), aggregator.IntervalStart);
			f.AssertDestAt("6:00", 20, TimeValueFlags.Incomplete);
			// Test aggregator's RecordAdded event
			Assert.AreEqual(f.Dest, f.LastEventSender);
			AssertRecordNoTime(new TimeValue(20, TimeValueFlags.Incomplete), f.LastAddedRecord);
		});
		// The new record's value is only folded into the running minimum when the next record
		// arrives, so the just-added 10 does not lower the minimum yet.
		f.Step(2, "6:30", 10, _ =>
		{
			f.AssertDestAt("6:00", 20, TimeValueFlags.Incomplete);
			// Test aggregator's RecordAdded event
			AssertRecordNoTime(new TimeValue(20, TimeValueFlags.Incomplete), f.LastAddedRecord);
		});
		f.Step(3, "7:00", 40, _ =>
		{
			Assert.AreEqual(f.At("7:00"), aggregator.IntervalStart);
			f.AssertDestAt("6:00", 10);
			f.AssertDestAt("7:00", 40, TimeValueFlags.Incomplete);
		});
		f.Step(4, "7:30", 30, _ =>
		{
			f.AssertDestAt("6:00", 10);   // Unchanged
			f.AssertDestAt("7:00", 40, TimeValueFlags.Incomplete);
		});
		f.Step(5, "8:00", 50, _ =>
		{
			Assert.AreEqual(f.At("8:00"), aggregator.IntervalStart);
			f.AssertDestAt("7:00", 30);
			f.AssertDestAt("8:00", 50, TimeValueFlags.Incomplete);
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void AggregateRatedValues()
	{
		// Constant value 10 keeps the minimum trivial so the test is purely about the rating
		using var f = new SeriesFixture();
		using var aggregator = new MinimumAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:00", 10, _ =>
		{
			f.AssertDestAt("6:00", 10, TimeValueFlags.Incomplete);
		});
		f.Step(2, "6:15", 10, TimeValueFlags.Good, _ =>
		{
			f.AssertDestAt("6:00", 10, TimeValueFlags.Good | TimeValueFlags.Incomplete);
		});
		f.Step(3, "6:30", 10, TimeValueFlags.Error, _ =>
		{
			f.AssertDestAt("6:00", 10, TimeValueFlags.Error | TimeValueFlags.Incomplete);
		});
		f.Step(4, "6:45", 10, TimeValueFlags.Warning, _ =>
		{
			f.AssertDestAt("6:00", 10, TimeValueFlags.Error | TimeValueFlags.Incomplete);
		});
		f.Step(5, "7:00", 10, _ =>
		{
			f.AssertDestAt("6:00", 10, TimeValueFlags.Error);
			f.AssertDestAt("7:00", 10, TimeValueFlags.Incomplete);
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void AggregateValuesWithOtherFlags()
	{
		using var f = new SeriesFixture();
		using var aggregator = new MinimumAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:00", 10, _ =>
		{
			f.AssertDestAt("6:00", 10, TimeValueFlags.Incomplete);
		});
		f.Step(2, "6:15", 10, TimeValueFlags.Implausible, _ =>
		{
			f.AssertDestAt("6:00", 10, TimeValueFlags.Implausible | TimeValueFlags.Incomplete);
		});
		f.Step(3, "6:30", 10, TimeValueFlags.Incomplete, _ =>
		{
			f.AssertDestAt("6:00", 10, TimeValueFlags.Implausible | TimeValueFlags.Incomplete);
		});
		f.Step(4, "7:00", 10, _ =>
		{
			f.AssertDestAt("6:00", 10, TimeValueFlags.Implausible | TimeValueFlags.Incomplete);
			f.AssertDestAt("7:00", 10, TimeValueFlags.Incomplete);
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void AggregateWithMissingRecordInInterval()
	{
		using var f = new SeriesFixture();
		using var aggregator = new MinimumAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:00", 10, _ =>
		{
			f.AssertDestAt("6:00", 10, TimeValueFlags.Incomplete);
		});
		// Values of Missing records are ignored completely
		f.Step(2, "6:30", 999, TimeValueFlags.Missing, _ =>
		{
			f.AssertDestAt("6:00", 10, TimeValueFlags.Incomplete);
		});
		f.Step(3, "6:45", 10, _ =>
		{
			f.AssertDestAt("6:00", 10, TimeValueFlags.Incomplete);
		});
		f.Step(4, "7:00", 10, _ =>
		{
			f.AssertDestAt("6:00", 10, TimeValueFlags.Incomplete);
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void MarkIntervalMissingWhenAllRecordsMissing()
	{
		using var f = new SeriesFixture();
		using var aggregator = new MinimumAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:00", 0, TimeValueFlags.Missing, _ =>
		{
			Assert.AreEqual(f.At("6:00"), aggregator.IntervalStart);
			f.AssertDestMissingAt("6:00");
		});
		f.Step(2, "6:30", 0, TimeValueFlags.Missing, _ =>
		{
			f.AssertDestMissingAt("6:00");
		});
		f.Step(3, "7:00", 10, _ =>
		{
			Assert.AreEqual(f.At("7:00"), aggregator.IntervalStart);
			f.AssertDestMissingAt("6:00");
			f.AssertDestAt("7:00", 10, TimeValueFlags.Incomplete);
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void CarryMissingForwardToFollowingIntervals()
	{
		using var f = new SeriesFixture();
		using var aggregator = new MinimumAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:00", 10, _ =>
		{
			f.AssertDestAt("6:00", 10, TimeValueFlags.Incomplete);
		});
		f.Step(2, "6:30", 0, TimeValueFlags.Missing, _ =>
		{
			f.AssertDestAt("6:00", 10, TimeValueFlags.Incomplete);
		});
		f.Step(3, "9:00", 20, _ =>
		{
			Assert.AreEqual(f.At("9:00"), aggregator.IntervalStart);
			f.AssertDestAt("6:00", 10, TimeValueFlags.Incomplete);
			f.AssertDestMissingAt("7:00");
			f.AssertDestMissingAt("8:00");
			f.AssertDestAt("9:00", 20, TimeValueFlags.Incomplete);
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void CarryForwardFromPreviousInterval()
	{
		using var f = new SeriesFixture();
		using var aggregator = new MinimumAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:15", 10, _ =>
		{
			f.AssertDestAt("6:00", 10, TimeValueFlags.Incomplete);
		});
		f.Step(2, "7:30", 20, _ =>
		{
			Assert.AreEqual(f.At("7:00"), aggregator.IntervalStart);
			f.AssertDestAt("6:00", 10);
			// 7:00 minimum is the carried-forward 10 (valid until 7:30), below the in-interval 20.
			f.AssertDestAt("7:00", 10, TimeValueFlags.Incomplete);
		});
		f.Step(3, "8:30", 30, _ =>
		{
			Assert.AreEqual(f.At("8:00"), aggregator.IntervalStart);
			f.AssertDestAt("7:00", 10);
			f.AssertDestAt("8:00", 20, TimeValueFlags.Incomplete);
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void CarryForwardAcrossSkippedIntervals()
	{
		using var f = new SeriesFixture();
		using var aggregator = new MinimumAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:15", 10, _ =>
		{
			f.AssertDestAt("6:00", 10, TimeValueFlags.Incomplete);
		});
		f.Step(2, "9:30", 20, _ =>
		{
			Assert.AreEqual(f.At("9:00"), aggregator.IntervalStart);
			f.AssertDestAt("6:00", 10);
			f.AssertDestAt("7:00", 10);
			f.AssertDestAt("8:00", 10);
			f.AssertDestAt("9:00", 10, TimeValueFlags.Incomplete);
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void CarryForwardPreservesRatingsAndFlags()
	{
		using var f = new SeriesFixture();
		using var aggregator = new MinimumAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:15", 10, TimeValueFlags.Warning, _ =>
		{
			f.AssertDestAt("6:00", 10, TimeValueFlags.Warning | TimeValueFlags.Incomplete);
		});
		f.Step(2, "8:30", 20, _ =>
		{
			f.AssertDestAt("6:00", 10, TimeValueFlags.Warning);
			f.AssertDestAt("7:00", 10, TimeValueFlags.Warning);
			f.AssertDestAt("8:00", 10, TimeValueFlags.Warning | TimeValueFlags.Incomplete);
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void AggregateOutOfOrderRecordsWithinInterval()
	{
		using var f = new SeriesFixture();
		using var aggregator = new MinimumAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:00", 40, _ =>
		{
			f.AssertDestAt("6:00", 40, TimeValueFlags.Incomplete);
		});
		f.Step(2, "6:40", 30, _ =>
		{
			f.AssertDestAt("6:00", 40, TimeValueFlags.Incomplete);
		});
		// 6:20 (value 10) arrives after 6:40 (out of order) but within the same interval: the
		// interval restarts and the minimum drops to the new lowest value.
		f.Step(3, "6:20", 10, _ =>
		{
			f.AssertDestAt("6:00", 10, TimeValueFlags.Incomplete);
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void FinishIntervalForcesCompletion()
	{
		using var f = new SeriesFixture();
		using var aggregator = new MinimumAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:15", 10, _ =>
		{
			Assert.AreEqual(f.At("6:00"), aggregator.IntervalStart);
			f.AssertDestAt("6:00", 10, TimeValueFlags.Incomplete);
		});
		aggregator.FinishInterval(f.At("7:00"));
		f.StepNoAdd(2, _ =>
		{
			Assert.AreEqual(f.At("7:00"), aggregator.IntervalStart);
			f.AssertDestAt("6:00", 10);
			f.AssertDestAt("7:00", 10, TimeValueFlags.Incomplete);
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void SuppressCarryForwardForRecordAtIntervalStart()
	{
		using var f = new SeriesFixture();
		using var aggregator = new MinimumAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:15", 10, _ =>
		{
			f.AssertDestAt("6:00", 10, TimeValueFlags.Incomplete);
		});
		// 7:00 lands exactly on the interval start, so 10 is NOT carried forward: 7:00's minimum is
		// the in-interval 20.
		f.Step(2, "7:00", 20, _ =>
		{
			Assert.AreEqual(f.At("7:00"), aggregator.IntervalStart);
			f.AssertDestAt("6:00", 10);
			f.AssertDestAt("7:00", 20, TimeValueFlags.Incomplete);
		});

		f.AssertAllStepsPassed();
	}

	// TODO: Remove after reviewing above new tests
	//[TestMethod]
	public void Aggregate()
	{
		using var f = new SeriesFixture();

		using var aggregator = new MinimumAggregator(f.Source, f.Dest);
		aggregator.Initialize();
		f.CaptureDestEvents();

		f.Step(0, "6:00", 2, _ =>
		{
			Assert.AreEqual(f.At("6:00"), aggregator.IntervalStart);
			Assert.AreEqual(f.Dest, f.LastEventSender);
			AssertRecordNoTime(new TimeValue(2, TimeValueFlags.Incomplete), f.LastAddedRecord);
			f.AssertDestAt("6:00", 2, TimeValueFlags.Incomplete);
		});
		f.Step(1, "6:06", 1, _ =>
		{
			// MinimumAggregator.Update only "applies" the previous record's value to the running min
			// when the new record arrives. The new record's own value is held back until the next
			// one. So adding (6:06, 1) leaves dest at 6:00 holding 2 (the previous value), not 1.
			Assert.AreEqual(f.At("6:00"), aggregator.IntervalStart);
			AssertRecordNoTime(new TimeValue(2, TimeValueFlags.Incomplete), f.LastAddedRecord);
			f.AssertDestAt("6:00", 2, TimeValueFlags.Incomplete);
		});
		f.Step(2, "7:00", 3, _ =>
		{
			Assert.AreEqual(f.At("7:00"), aggregator.IntervalStart);
			f.AssertDestAt("6:00", 1);
			f.AssertDestAt("7:00", 3, TimeValueFlags.Incomplete);
		});
		f.Step(3, "7:30", 4, _ =>
		{
			Assert.AreEqual(f.At("7:00"), aggregator.IntervalStart);
			f.AssertDestAt("6:00", 1);
			f.AssertDestAt("7:00", 3, TimeValueFlags.Incomplete);
		});
		f.Step(4, "8:00", 5, _ =>
		{
			Assert.AreEqual(f.At("8:00"), aggregator.IntervalStart);
			f.AssertDestAt("6:00", 1);
			f.AssertDestAt("7:00", 3);
			f.AssertDestAt("8:00", 5, TimeValueFlags.Incomplete);
		});
		// step 5: no asserts in original test
		f.Step(5, "8:15", 6, _ => { });
		f.Step(6, "8:30", 7, _ =>
		{
			Assert.AreEqual(f.At("8:00"), aggregator.IntervalStart);
			f.AssertDestAt("8:00", 5, TimeValueFlags.Incomplete);
		});
		f.Step(7, "8:30", 8, _ =>
		{
			Assert.AreEqual(f.At("8:00"), aggregator.IntervalStart);
			f.AssertDestAt("8:00", 5, TimeValueFlags.Incomplete);
		});
		f.Step(8, "8:15", 9, _ =>
		{
			Assert.AreEqual(f.At("8:00"), aggregator.IntervalStart);
			f.AssertDestAt("8:00", 5, TimeValueFlags.Incomplete);
		});
		f.Step(9, "8:45", 10, _ =>
		{
			Assert.AreEqual(f.At("8:00"), aggregator.IntervalStart);
			f.AssertDestAt("8:00", 5, TimeValueFlags.Incomplete);
		});
		f.Step(10, "9:15", 11, _ =>
		{
			// New interval 9:00. Start() seeds state.Min from the previous interval's last record
			// (8:45, value 10), then folds in the new record (9:15, value 11) → min = 10.
			Assert.AreEqual(f.At("9:00"), aggregator.IntervalStart);
			f.AssertDestAt("8:00", 5);
			f.AssertDestAt("9:00", 10, TimeValueFlags.Incomplete);
		});
		f.Step(11, "9:30", 12, _ =>
		{
			Assert.AreEqual(f.At("9:00"), aggregator.IntervalStart);
			f.AssertDestAt("9:00", 10, TimeValueFlags.Incomplete);
		});
		f.Step(12, "13:30", 13, _ =>
		{
			Assert.AreEqual(f.At("13:00"), aggregator.IntervalStart);
			f.AssertDestAt("9:00", 10);
			f.AssertDestAt("10:00", 12);
			f.AssertDestAt("11:00", 12);
			f.AssertDestAt("12:00", 12);
			f.AssertDestAt("13:00", 12, TimeValueFlags.Incomplete);
			f.AssertDestEmptyAt("14:00");
		});
		f.Step(13, "14:00", 14, _ =>
		{
			Assert.AreEqual(f.At("14:00"), aggregator.IntervalStart);
			f.AssertDestAt("12:00", 12);
			f.AssertDestAt("13:00", 12);
			f.AssertDestAt("14:00", 14, TimeValueFlags.Incomplete);
		});
		f.Step(14, "10:12", 15, _ =>
		{
			Assert.AreEqual(f.At("10:00"), aggregator.IntervalStart);
			f.AssertDestAt("10:00", 12);
			f.AssertDestAt("11:00", 15);
			f.AssertDestAt("12:00", 15);
			f.AssertDestAt("13:00", 13);
		});
		f.Step(15, "15:45", 16, _ =>
		{
			// New interval 15:00. Start() folds in previous-interval last record (14:00, value 14)
			// and the new record (15:45, value 16). Min over both = 14.
			Assert.AreEqual(f.At("15:00"), aggregator.IntervalStart);
			f.AssertDestAt("13:00", 13);
			f.AssertDestAt("14:00", 14);
			f.AssertDestAt("15:00", 14, TimeValueFlags.Incomplete);
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void IgnoreRecordOlderThanLength()
	{
		using var f = new SeriesFixture();
		using var aggregator = new MinimumAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.AddSourceRecord("10:15", 5);
		Assert.AreEqual(f.At("10:00"), aggregator.IntervalStart);
		f.AssertDestAt("10:00", 5, TimeValueFlags.Incomplete);

		f.AddSourceRecord("-2.04:00", 99);

		Assert.AreEqual(f.At("10:00"), aggregator.IntervalStart);
		f.AssertDestAt("10:00", 5, TimeValueFlags.Incomplete);
	}

	[TestMethod]
	public void UpdatePastIntervalsWhenOutOfOrderEarlierTime()
	{
		// Establish state at 10:00 with one record, then add an earlier in-window record at 5:15.
		// Aggregator rewinds IntervalStart to 5:00 and forward-fills 6:00 to 9:00 with the rewind
		// record's value (Minimum forward-fills empty intervals).
		// Record times are deliberately a few minutes into each hour, NOT on the interval
		// boundary; otherwise the carry-forward of a previous interval's last value into the new
		// interval would not be exercised.
		using var f = new SeriesFixture();
		using var aggregator = new MinimumAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.AddSourceRecord("10:15", 5);
		Assert.AreEqual(f.At("10:00"), aggregator.IntervalStart);

		f.AddSourceRecord("5:15", 3);

		Assert.AreEqual(f.At("5:00"), aggregator.IntervalStart);
		f.AssertDestAt("5:00", 3);
		f.AssertDestAt("6:00", 3);
		f.AssertDestAt("7:00", 3);
		f.AssertDestAt("8:00", 3);
		f.AssertDestAt("9:00", 3);
	}

	// TODO: Remove after reviewing above new tests
	//[TestMethod]
	public void AggregateWithMissing()
	{
		using var f = new SeriesFixture();
		using var aggregator = new MinimumAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(0, "6:00", 1, _ =>
		{
			Assert.AreEqual(f.At("6:00"), aggregator.IntervalStart);
			f.AssertDestAt("6:00", 1, TimeValueFlags.Incomplete);
		});
		f.Step(1, "6:06", 2, TimeValueFlags.Missing, _ =>
		{
			Assert.AreEqual(f.At("6:00"), aggregator.IntervalStart);
			f.AssertDestAt("6:00", 1, TimeValueFlags.Incomplete);
		});
		f.Step(2, "6:30", 3, _ =>
		{
			Assert.AreEqual(f.At("6:00"), aggregator.IntervalStart);
			f.AssertDestAt("6:00", 1, TimeValueFlags.Incomplete);
		});
		f.Step(3, "7:30", 4, _ =>
		{
			Assert.AreEqual(f.At("7:00"), aggregator.IntervalStart);
			f.AssertDestAt("6:00", 1, TimeValueFlags.Incomplete);
			f.AssertDestAt("7:00", 3, TimeValueFlags.Incomplete);
		});
		f.Step(4, "8:00", 5, TimeValueFlags.Missing, _ =>
		{
			Assert.AreEqual(f.At("8:00"), aggregator.IntervalStart);
			f.AssertDestAt("7:00", 3);
			f.AssertDestMissingAt("8:00");
		});
		f.Step(5, "8:15", 6, _ =>
		{
			Assert.AreEqual(f.At("8:00"), aggregator.IntervalStart);
			f.AssertDestAt("8:00", 6, TimeValueFlags.Incomplete);
		});
		f.Step(6, "8:45", 7, TimeValueFlags.Missing, _ =>
		{
			Assert.AreEqual(f.At("8:00"), aggregator.IntervalStart);
			f.AssertDestAt("8:00", 6, TimeValueFlags.Incomplete);
		});
		f.Step(7, "10:15", 8, step =>
		{
			Assert.AreEqual(f.At("10:00"), aggregator.IntervalStart);
			f.AssertDestAt("8:00", 6, TimeValueFlags.Incomplete);
			f.AssertDestMissingAt("9:00");
			f.AssertDestAt("10:00", 8, TimeValueFlags.Incomplete);

			// Simulate delay and finish current interval as the next one starts
			aggregator.FinishInterval(f.At("11:00"));

			f.AssertDestAt("11:00", 8, TimeValueFlags.Incomplete);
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
			f.AssertDestMissingAt("12:00");
			// NOTE: For an empty interval after a missing record, the empty record would be more
			// suitable, but that's way harder to generate, so we just keep the missing rating
			// forever until some value appears again.
			f.AssertDestAt("13:00", 10, TimeValueFlags.Incomplete);
		});

		f.AssertAllStepsPassed();
	}

	// TODO: Remove after reviewing above new tests
	//[TestMethod]
	public void AggregateWithRatingsAndFlags()
	{
		using var f = new SeriesFixture();
		using var aggregator = new MinimumAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(0, "6:00", 1, _ =>
			f.AssertDestAtWithMinMax("6:00", 1, 1, 1, TimeValueFlags.Incomplete));
		f.Step(1, "6:06", 1, TimeValueFlags.Good, _ =>
			f.AssertDestAtWithMinMax("6:00", 1, 1, 1, TimeValueFlags.Good | TimeValueFlags.Incomplete));
		f.Step(2, "6:12", 1, TimeValueFlags.Missing, _ =>
			f.AssertDestAtWithMinMax("6:00", 1, 1, 1, TimeValueFlags.Good | TimeValueFlags.Incomplete));
		f.Step(3, "6:30", 1, TimeValueFlags.Error, _ =>
			f.AssertDestAtWithMinMax("6:00", 1, 1, 1, TimeValueFlags.Error | TimeValueFlags.Incomplete));
		f.Step(4, "6:45", 1, TimeValueFlags.Warning, _ =>
			f.AssertDestAtWithMinMax("6:00", 1, 1, 1, TimeValueFlags.Error | TimeValueFlags.Incomplete));
		f.Step(5, "7:10", 1, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 1, 1, 1, TimeValueFlags.Error | TimeValueFlags.Incomplete);
			f.AssertDestAtWithMinMax("7:00", 1, 1, 1, TimeValueFlags.Warning | TimeValueFlags.Incomplete);
		});
		f.Step(6, "7:20", 1, TimeValueFlags.Incomplete, _ =>
			f.AssertDestAtWithMinMax("7:00", 1, 1, 1, TimeValueFlags.Warning | TimeValueFlags.Incomplete));
		f.Step(7, "7:30", 1, _ =>
			f.AssertDestAtWithMinMax("7:00", 1, 1, 1, TimeValueFlags.Warning | TimeValueFlags.Incomplete));
		f.Step(8, "8:00", 1, _ =>
		{
			f.AssertDestAtWithMinMax("7:00", 1, 1, 1, TimeValueFlags.Warning | TimeValueFlags.Incomplete);
			f.AssertDestAtWithMinMax("8:00", 1, 1, 1, TimeValueFlags.Incomplete);
		});
		f.Step(9, "8:10", 1, TimeValueFlags.Implausible, _ =>
			f.AssertDestAtWithMinMax("8:00", 1, 1, 1, TimeValueFlags.Implausible | TimeValueFlags.Incomplete));
		f.Step(10, "10:15", 1, _ =>
		{
			f.AssertDestAtWithMinMax("8:00", 1, 1, 1, TimeValueFlags.Implausible);
			f.AssertDestAtWithMinMax("9:00", 1, 1, 1, TimeValueFlags.Implausible);
			f.AssertDestAtWithMinMax("10:00", 1, 1, 1, TimeValueFlags.Implausible | TimeValueFlags.Incomplete);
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

		using var aggregator = new MinimumAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		foreach (var record in records)
		{
			aggregator.Add(record);
		}

		f.AssertDestEmptyAt("1:00");
		f.AssertDestAt("2:00", 18);
		f.AssertDestAt("3:00", 18);
		f.AssertDestAt("4:00", 18);
		f.AssertDestAt("5:00", 18);
		f.AssertDestAt("6:00", 1);
		f.AssertDestAt("7:00", 3);
		f.AssertDestAt("8:00", 5);
		f.AssertDestAt("9:00", 10);
		f.AssertDestAt("10:00", 12);
		f.AssertDestAt("11:00", 15);
		f.AssertDestAt("12:00", 15);
		f.AssertDestAt("13:00", 13);
		f.AssertDestAt("14:00", 14);
		f.AssertDestAt("15:00", 14, TimeValueFlags.Incomplete);
	}

	[TestMethod]
	public void AggregateTwoLevels()
	{
		using var tempDir = new TempDirectory();
		var sourceConfig = new TimeSeriesConfig()
		{
			StorageType = TimeSeriesStorageType.Float64,
			Interval = Duration.Parse("P1D"),
			Length = Duration.Parse("P7D")
		};
		var dest1Config = new TimeSeriesConfig()
		{
			StorageType = TimeSeriesStorageType.Float64,
			Interval = Duration.Parse("PT1M"),
			Length = Duration.Parse("P1D"),
			HasMinMaxValues = true
		};
		var dest2Config = new TimeSeriesConfig()
		{
			StorageType = TimeSeriesStorageType.Float64,
			Interval = Duration.Parse("PT5M"),
			Length = Duration.Parse("P1D"),
			HasMinMaxValues = true
		};
		var startTime = TestAnchorDate.AddHours(9);

		using var sourceSeries = new FlexibleTimeSeries(tempDir.FullName, "src_", sourceConfig);
		using var dest1Series = new FixedTimeSeries(tempDir.FullName, dest1Config.Interval.ToString(), dest1Config);
		using var dest2Series = new FixedTimeSeries(tempDir.FullName, dest2Config.Interval.ToString(), dest2Config);

		using var aggregator1 = new MinimumAggregator(sourceSeries, dest1Series);
		using var aggregator2 = new MinimumAggregator(dest1Series, dest2Series);
		aggregator1.Initialize();
		aggregator2.Initialize();

		for (var time = startTime; time <= startTime.AddHours(40); time += TimeSpan.FromSeconds(15))
		{
			double value = Math.Sin(time.TimeOfDay.TotalSeconds / 86400 * (2 * Math.PI)) * 50 + 50;
			var record = new TimeValue(time, value);
			sourceSeries.AddOrUpdate(record);
		}

		var prevRecord = TimeValue.Empty;
		foreach (var record in dest1Series.GetRange(DateTime.MinValue, DateTime.MaxValue))
		{
			if (!prevRecord.IsEmpty)
			{
				Assert.AreNotEqual(prevRecord.Value, record.Value);
				Assert.IsTrue(Math.Abs(record.Value - prevRecord.Value) < 0.25);
			}
			prevRecord = record;
		}

		prevRecord = TimeValue.Empty;
		foreach (var record in dest2Series.GetRange(DateTime.MinValue, DateTime.MaxValue))
		{
			if (!prevRecord.IsEmpty)
			{
				Assert.AreNotEqual(prevRecord.Value, record.Value);
				Assert.IsTrue(Math.Abs(record.Value - prevRecord.Value) < 1.1);
			}
			prevRecord = record;
		}
	}

	[TestMethod]
	public void AggregateTwoLevelsWithMissing()
	{
		using var tempDir = new TempDirectory();
		var sourceConfig = new TimeSeriesConfig()
		{
			StorageType = TimeSeriesStorageType.Float64,
			Interval = Duration.Parse("P1D"),
			Length = Duration.Parse("P7D")
		};
		var dest1Config = new TimeSeriesConfig()
		{
			StorageType = TimeSeriesStorageType.Float64,
			Interval = Duration.Parse("PT1M"),
			Length = Duration.Parse("P1D")
		};
		var dest2Config = new TimeSeriesConfig()
		{
			StorageType = TimeSeriesStorageType.Float64,
			Interval = Duration.Parse("PT5M"),
			Length = Duration.Parse("P1D")
		};
		var startTime = TestAnchorDate.AddHours(9);

		using var sourceSeries = new FlexibleTimeSeries(tempDir.FullName, "src_", sourceConfig);
		using var dest1Series = new FixedTimeSeries(tempDir.FullName, dest1Config.Interval.ToString(), dest1Config);
		using var dest2Series = new FixedTimeSeries(tempDir.FullName, dest2Config.Interval.ToString(), dest2Config);

		using var aggregator1 = new MinimumAggregator(sourceSeries, dest1Series);
		using var aggregator2 = new MinimumAggregator(dest1Series, dest2Series);
		aggregator1.Initialize();
		aggregator2.Initialize();

		int count = 0;
		for (var time = startTime; time <= startTime.AddMinutes(60); time += TimeSpan.FromSeconds(30))
		{
			count++;
			TimeValue record = default;
			if (time.Minute < 16 || time.Minute >= 40)
			{
				record = new TimeValue(time, count);
				sourceSeries.AddOrUpdate(record);
			}
			else if (time.Minute == 16 && time.Second == 0)
			{
				record = new TimeValue(time, 0, TimeValueFlags.Missing);
				sourceSeries.AddOrUpdate(record);
			}

			if (record != default)
			{
				var currentDest1Record = dest1Series.GetLatest(time, 1).First();
				Assert.AreEqual(record.IsMissing, currentDest1Record.IsMissing);

				var currentDest2Record = dest2Series.GetLatest(time, 1).First();
				if (time.Minute < 16)
				{
					Assert.IsFalse(currentDest2Record.IsMissing);
				}
				else if (time.Minute < 20)
				{
					Assert.IsFalse(currentDest2Record.IsMissing);
					Assert.IsTrue(currentDest2Record.Flags.HasFlag(TimeValueFlags.Incomplete));
				}
				else if (time.Minute < 40)
				{
					Assert.IsTrue(currentDest2Record.IsMissing);
				}
				else
				{
					Assert.IsFalse(currentDest2Record.IsMissing);
				}
			}
		}

		// Check destination 1 missing range
		var dest1Record = dest1Series.Get(startTime.AddMinutes(0));
		Assert.IsFalse(dest1Record.IsMissing);

		dest1Record = dest1Series.Get(startTime.AddMinutes(15));
		Assert.IsFalse(dest1Record.IsMissing);
		Assert.IsFalse(dest1Record.Flags.HasFlag(TimeValueFlags.Incomplete));

		dest1Record = dest1Series.Get(startTime.AddMinutes(16));
		Assert.IsTrue(dest1Record.IsMissing);

		dest1Record = dest1Series.Get(startTime.AddMinutes(17));
		Assert.IsTrue(dest1Record.IsMissing);

		dest1Record = dest1Series.Get(startTime.AddMinutes(39));
		Assert.IsTrue(dest1Record.IsMissing);

		dest1Record = dest1Series.Get(startTime.AddMinutes(40));
		Assert.IsFalse(dest1Record.IsMissing);

		// Check destination 2 missing range
		var dest2Record = dest2Series.Get(startTime.AddMinutes(0));
		Assert.IsFalse(dest2Record.IsMissing);

		dest2Record = dest2Series.Get(startTime.AddMinutes(10));
		Assert.IsFalse(dest2Record.IsMissing);
		Assert.IsFalse(dest2Record.Flags.HasFlag(TimeValueFlags.Incomplete));

		dest2Record = dest2Series.Get(startTime.AddMinutes(15));
		Assert.IsFalse(dest2Record.IsMissing);
		Assert.IsTrue(dest2Record.Flags.HasFlag(TimeValueFlags.Incomplete));

		dest2Record = dest2Series.Get(startTime.AddMinutes(20));
		Assert.IsTrue(dest2Record.IsMissing);

		dest2Record = dest2Series.Get(startTime.AddMinutes(25));
		Assert.IsTrue(dest2Record.IsMissing);

		dest2Record = dest2Series.Get(startTime.AddMinutes(35));
		Assert.IsTrue(dest2Record.IsMissing);

		dest2Record = dest2Series.Get(startTime.AddMinutes(40));
		Assert.IsFalse(dest2Record.IsMissing);
	}
}
