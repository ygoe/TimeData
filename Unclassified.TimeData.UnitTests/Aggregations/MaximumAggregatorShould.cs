using Unclassified.TimeData.Aggregations;
using Unclassified.TimeData.Storage;
using Unclassified.TimeData.UnitTests.Helpers;
using static Unclassified.TimeData.UnitTests.Helpers.TestHelper;

namespace Unclassified.TimeData.UnitTests.Aggregations;

[TestClass]
public class MaximumAggregatorShould
{
	[TestMethod]
	public void AggregateUnratedValues()
	{
		using var f = new SeriesFixture();
		using var aggregator = new MaximumAggregator(f.Source, f.Dest);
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
		// The new record's value is only folded into the running maximum when the next record
		// arrives, so the just-added 10 leaves the maximum at 20.
		f.Step(2, "6:30", 10, _ =>
		{
			f.AssertDestAt("6:00", 20, TimeValueFlags.Incomplete);
			// Test aggregator's RecordAdded event
			AssertRecordNoTime(new TimeValue(20, TimeValueFlags.Incomplete), f.LastAddedRecord);
		});
		f.Step(3, "7:00", 40, _ =>
		{
			Assert.AreEqual(f.At("7:00"), aggregator.IntervalStart);
			f.AssertDestAt("6:00", 20);
			f.AssertDestAt("7:00", 40, TimeValueFlags.Incomplete);
		});
		f.Step(4, "7:30", 30, _ =>
		{
			f.AssertDestAt("6:00", 20);   // Unchanged
			f.AssertDestAt("7:00", 40, TimeValueFlags.Incomplete);
		});
		f.Step(5, "8:00", 50, _ =>
		{
			Assert.AreEqual(f.At("8:00"), aggregator.IntervalStart);
			f.AssertDestAt("7:00", 40);
			f.AssertDestAt("8:00", 50, TimeValueFlags.Incomplete);
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void AggregateRatedValues()
	{
		// Constant value 10 keeps the maximum trivial so the test is purely about the rating
		using var f = new SeriesFixture();
		using var aggregator = new MaximumAggregator(f.Source, f.Dest);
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
		f.Step(5, "7:15", 10, _ =>
		{
			f.AssertDestAt("6:00", 10, TimeValueFlags.Error);
			f.AssertDestAt("7:00", 10, TimeValueFlags.Warning | TimeValueFlags.Incomplete);
		});
		f.Step(6, "8:00", 10, _ =>
		{
			f.AssertDestAt("7:00", 10, TimeValueFlags.Warning);
			f.AssertDestAt("8:00", 10, TimeValueFlags.Incomplete);
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void AggregateValuesWithOtherFlags()
	{
		using var f = new SeriesFixture();
		using var aggregator = new MaximumAggregator(f.Source, f.Dest);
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
		using var aggregator = new MaximumAggregator(f.Source, f.Dest);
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
		using var aggregator = new MaximumAggregator(f.Source, f.Dest);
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
		using var aggregator = new MaximumAggregator(f.Source, f.Dest);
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
		// Descending values so the carried-forward value is the interval maximum and the
		// carry-forward effect is visible.
		using var f = new SeriesFixture();
		using var aggregator = new MaximumAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:15", 30, _ =>
		{
			f.AssertDestAt("6:00", 30, TimeValueFlags.Incomplete);
		});
		f.Step(2, "7:30", 20, _ =>
		{
			Assert.AreEqual(f.At("7:00"), aggregator.IntervalStart);
			f.AssertDestAt("6:00", 30);
			// 7:00 maximum is the carried-forward 30 (valid until 7:30), above the in-interval 20.
			f.AssertDestAt("7:00", 30, TimeValueFlags.Incomplete);
		});
		f.Step(3, "8:30", 10, _ =>
		{
			Assert.AreEqual(f.At("8:00"), aggregator.IntervalStart);
			f.AssertDestAt("7:00", 30);
			f.AssertDestAt("8:00", 20, TimeValueFlags.Incomplete);
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void CarryForwardAcrossSkippedIntervals()
	{
		using var f = new SeriesFixture();
		using var aggregator = new MaximumAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:15", 30, _ =>
		{
			f.AssertDestAt("6:00", 30, TimeValueFlags.Incomplete);
		});
		f.Step(2, "9:30", 20, _ =>
		{
			Assert.AreEqual(f.At("9:00"), aggregator.IntervalStart);
			f.AssertDestAt("6:00", 30);
			f.AssertDestAt("7:00", 30);
			f.AssertDestAt("8:00", 30);
			f.AssertDestAt("9:00", 30, TimeValueFlags.Incomplete);
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void CarryForwardPreservesRatingsAndFlags()
	{
		using var f = new SeriesFixture();
		using var aggregator = new MaximumAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:15", 30, TimeValueFlags.Warning, _ =>
		{
			f.AssertDestAt("6:00", 30, TimeValueFlags.Warning | TimeValueFlags.Incomplete);
		});
		f.Step(2, "8:30", 20, _ =>
		{
			f.AssertDestAt("6:00", 30, TimeValueFlags.Warning);
			f.AssertDestAt("7:00", 30, TimeValueFlags.Warning);
			f.AssertDestAt("8:00", 30, TimeValueFlags.Warning | TimeValueFlags.Incomplete);
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void AggregateOutOfOrderRecordsWithinInterval()
	{
		using var f = new SeriesFixture();
		using var aggregator = new MaximumAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:00", 10, _ =>
		{
			f.AssertDestAt("6:00", 10, TimeValueFlags.Incomplete);
		});
		f.Step(2, "6:40", 20, _ =>
		{
			f.AssertDestAt("6:00", 10, TimeValueFlags.Incomplete);
		});
		// 6:20 (value 40) arrives after 6:40 (out of order) but within the same interval: the
		// interval restarts and the maximum rises to the new highest value.
		f.Step(3, "6:20", 40, _ =>
		{
			f.AssertDestAt("6:00", 40, TimeValueFlags.Incomplete);
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void FinishIntervalForcesCompletion()
	{
		using var f = new SeriesFixture();
		using var aggregator = new MaximumAggregator(f.Source, f.Dest);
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
			// 6:00 is finished (Incomplete cleared)
			f.AssertDestAt("6:00", 10);
			f.AssertDestEmptyAt("7:00");
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void SuppressCarryForwardForRecordAtIntervalStart()
	{
		using var f = new SeriesFixture();
		using var aggregator = new MaximumAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:15", 30, _ =>
		{
			f.AssertDestAt("6:00", 30, TimeValueFlags.Incomplete);
		});
		// 7:00 lands exactly on the interval start, so 30 is NOT carried forward: 7:00's maximum is
		// the in-interval 20.
		f.Step(2, "7:00", 20, _ =>
		{
			Assert.AreEqual(f.At("7:00"), aggregator.IntervalStart);
			f.AssertDestAt("6:00", 30);
			f.AssertDestAt("7:00", 20, TimeValueFlags.Incomplete);
		});

		f.AssertAllStepsPassed();
	}

	// TODO: Check whether this test is still needed
	[TestMethod]
	public void AggregateMinMaxSourceUsingMaxValue()
	{
		// Regression test for a copy-paste bug in MaximumAggregator.Start(): when the source carries
		// distinct min/max ranges (HasMinMaxValues, e.g. a second-level aggregation over a min/max
		// destination series), folding a record into the running maximum must use its MaxValue, not
		// its MinValue. Using MinValue understated the maximum.
		//
		// Every record below has Value/MinValue/MaxValue deliberately spread apart so that the three
		// candidates would each produce a different result; the assertions pin the maximum to the
		// MaxValue.
		var sourceConfig = new TimeSeriesConfig
		{
			StorageType = TimeSeriesStorageType.Float64,
			Interval = Duration.Parse("PT1H"),
			Length = Duration.Parse("P1D"),
			HasMinMaxValues = true
		};
		using var f = new SeriesFixture(sourceConfig);

		using var aggregator = new MaximumAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		// First record ever: Add() routes straight to Start(), which folds this single record into
		// the running max. MaxValue (90) must win over Value (50) and MinValue (10).
		f.Source.AddOrUpdate(new TimeValue(f.At("6:30"), 50, 10, 90));
		Assert.AreEqual(f.At("6:00"), aggregator.IntervalStart);
		f.AssertDestAt("6:00", 90, TimeValueFlags.Incomplete);

		// New interval at 7:00. Start() seeds the running max from the previous interval's last
		// record carried forward (6:30, max 90), then folds in the in-interval record (7:30, max 60).
		// The carried-forward MaxValue 90 must dominate; the buggy MinValue path would have yielded
		// max(20, 20) = 20 here. Finishing the 6:00 interval also clears its Incomplete flag.
		f.Source.AddOrUpdate(new TimeValue(f.At("7:30"), 50, 20, 60));
		Assert.AreEqual(f.At("7:00"), aggregator.IntervalStart);
		f.AssertDestAt("6:00", 90);
		f.AssertDestAt("7:00", 90, TimeValueFlags.Incomplete);
	}
}
