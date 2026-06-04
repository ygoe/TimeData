using Unclassified.TimeData.Aggregations;
using Unclassified.TimeData.Storage;
using Unclassified.TimeData.UnitTests.Helpers;
using static Unclassified.TimeData.UnitTests.Helpers.TestHelper;

namespace Unclassified.TimeData.UnitTests;

[TestClass]
public class DurationAggregatorShould
{
	private object? lastEventSender;
	private TimeValue lastAddedRecord;

	private void OnRecordAdded(object? sender, TimeValue record)
	{
		lastEventSender = sender;
		lastAddedRecord = record;
	}

	[TestMethod]
	public void AggregateUnratedValues()
	{
		using var f = new SeriesFixture(destConfig: SeriesFixture.DefaultHourlyDestConfig());
		using var aggregator = new DurationAggregator(f.Source, f.Dest, [(1, 1)]);
		aggregator.Initialize();
		f.CaptureDestEvents();

		f.Step(1, "6:00", 1, _ =>
		{
			Assert.AreEqual(f.At("6:00"), aggregator.IntervalStart);
			f.AssertDestAt("6:00", 0, TimeValueFlags.Incomplete);
			// Test aggregator's RecordAdded event
			Assert.AreEqual(f.Dest, f.LastEventSender);
			AssertRecordNoTime(new TimeValue(0, TimeValueFlags.Incomplete), f.LastAddedRecord);
		});
		f.Step(2, "6:30", 0, _ =>
		{
			f.AssertDestAt("6:00", 30 * 60, TimeValueFlags.Incomplete);
			// Test aggregator's RecordAdded event
			AssertRecordNoTime(new TimeValue(30 * 60, TimeValueFlags.Incomplete), f.LastAddedRecord);
		});
		f.Step(3, "7:00", 1, _ =>
		{
			Assert.AreEqual(f.At("7:00"), aggregator.IntervalStart);
			f.AssertDestAt("6:00", 30 * 60);
			f.AssertDestAt("7:00", 0, TimeValueFlags.Incomplete);
		});
		f.Step(4, "7:30", 1, _ =>
		{
			f.AssertDestAt("6:00", 30 * 60);   // Unchanged
			f.AssertDestAt("7:00", 30 * 60, TimeValueFlags.Incomplete);
		});
		f.Step(5, "8:00", 0, _ =>
		{
			Assert.AreEqual(f.At("8:00"), aggregator.IntervalStart);
			f.AssertDestAt("7:00", 60 * 60);
			f.AssertDestAt("8:00", 0, TimeValueFlags.Incomplete);
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void AggregateRatedValues()
	{
		// Duration ignores rating flags entirely (the result is a time, not a value); only the
		// in-range duration accrues.
		using var f = new SeriesFixture(destConfig: SeriesFixture.DefaultHourlyDestConfig());
		using var aggregator = new DurationAggregator(f.Source, f.Dest, [(1, 1)]);
		aggregator.Initialize();

		f.Step(1, "6:00", 1, _ =>
		{
			f.AssertDestAt("6:00", 0, TimeValueFlags.Incomplete);
		});
		f.Step(2, "6:15", 1, TimeValueFlags.Good, _ =>
		{
			f.AssertDestAt("6:00", 15 * 60, TimeValueFlags.Incomplete);
		});
		f.Step(3, "6:30", 1, TimeValueFlags.Error, _ =>
		{
			f.AssertDestAt("6:00", 30 * 60, TimeValueFlags.Incomplete);
		});
		f.Step(4, "6:45", 1, TimeValueFlags.Warning, _ =>
		{
			f.AssertDestAt("6:00", 45 * 60, TimeValueFlags.Incomplete);
		});
		f.Step(5, "7:00", 1, _ =>
		{
			f.AssertDestAt("6:00", 60 * 60);
			f.AssertDestAt("7:00", 0, TimeValueFlags.Incomplete);
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void AggregateValuesWithOtherFlags()
	{
		// Duration also ignores Implausible and a source-provided Incomplete flag; only Missing
		// affects the result flags. The finished interval therefore carries no flags.
		using var f = new SeriesFixture(destConfig: SeriesFixture.DefaultHourlyDestConfig());
		using var aggregator = new DurationAggregator(f.Source, f.Dest, [(1, 1)]);
		aggregator.Initialize();

		f.Step(1, "6:00", 1, _ =>
		{
			f.AssertDestAt("6:00", 0, TimeValueFlags.Incomplete);
		});
		f.Step(2, "6:15", 1, TimeValueFlags.Implausible, _ =>
		{
			f.AssertDestAt("6:00", 15 * 60, TimeValueFlags.Incomplete);
		});
		f.Step(3, "6:30", 1, TimeValueFlags.Incomplete, _ =>
		{
			f.AssertDestAt("6:00", 30 * 60, TimeValueFlags.Incomplete);
		});
		f.Step(4, "7:00", 1, _ =>
		{
			f.AssertDestAt("6:00", 60 * 60);
			f.AssertDestAt("7:00", 0, TimeValueFlags.Incomplete);
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void AggregateWithMissingRecordInInterval()
	{
		using var f = new SeriesFixture(destConfig: SeriesFixture.DefaultHourlyDestConfig());
		using var aggregator = new DurationAggregator(f.Source, f.Dest, [(1, 1)]);
		aggregator.Initialize();

		f.Step(1, "6:00", 1, _ =>
		{
			f.AssertDestAt("6:00", 0, TimeValueFlags.Incomplete);
		});
		// The span from the missing record (6:30) until the next valid record (6:45) is not counted
		// because the value is unknown there; the interval is marked Incomplete.
		f.Step(2, "6:30", 1, TimeValueFlags.Missing, _ =>
		{
			f.AssertDestAt("6:00", 30 * 60, TimeValueFlags.Incomplete);
		});
		f.Step(3, "6:45", 1, _ =>
		{
			f.AssertDestAt("6:00", 30 * 60, TimeValueFlags.Incomplete);
		});
		f.Step(4, "7:00", 1, _ =>
		{
			f.AssertDestAt("6:00", 45 * 60, TimeValueFlags.Incomplete);
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void MarkIntervalMissingWhenAllRecordsMissing()
	{
		using var f = new SeriesFixture(destConfig: SeriesFixture.DefaultHourlyDestConfig());
		using var aggregator = new DurationAggregator(f.Source, f.Dest, [(1, 1)]);
		aggregator.Initialize();

		f.Step(1, "6:00", 1, TimeValueFlags.Missing, _ =>
		{
			Assert.AreEqual(f.At("6:00"), aggregator.IntervalStart);
			f.AssertDestMissingAt("6:00");
		});
		f.Step(2, "6:30", 1, TimeValueFlags.Missing, _ =>
		{
			f.AssertDestMissingAt("6:00");
		});
		f.Step(3, "7:00", 1, _ =>
		{
			Assert.AreEqual(f.At("7:00"), aggregator.IntervalStart);
			f.AssertDestMissingAt("6:00");
			f.AssertDestAt("7:00", 0, TimeValueFlags.Incomplete);
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void CarryMissingForwardToFollowingIntervals()
	{
		using var f = new SeriesFixture(destConfig: SeriesFixture.DefaultHourlyDestConfig());
		using var aggregator = new DurationAggregator(f.Source, f.Dest, [(1, 1)]);
		aggregator.Initialize();

		f.Step(1, "6:00", 1, _ =>
		{
			f.AssertDestAt("6:00", 0, TimeValueFlags.Incomplete);
		});
		f.Step(2, "6:30", 1, TimeValueFlags.Missing, _ =>
		{
			f.AssertDestAt("6:00", 30 * 60, TimeValueFlags.Incomplete);
		});
		f.Step(3, "9:00", 1, _ =>
		{
			Assert.AreEqual(f.At("9:00"), aggregator.IntervalStart);
			f.AssertDestAt("6:00", 30 * 60, TimeValueFlags.Incomplete);
			f.AssertDestMissingAt("7:00");
			f.AssertDestMissingAt("8:00");
			f.AssertDestAt("9:00", 0, TimeValueFlags.Incomplete);
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void CarryForwardFromPreviousInterval()
	{
		using var f = new SeriesFixture(destConfig: SeriesFixture.DefaultHourlyDestConfig());
		using var aggregator = new DurationAggregator(f.Source, f.Dest, [(1, 1)]);
		aggregator.Initialize();

		f.Step(1, "6:15", 1, _ =>
		{
			f.AssertDestAt("6:00", 0, TimeValueFlags.Incomplete);
		});
		f.Step(2, "7:30", 0, _ =>
		{
			Assert.AreEqual(f.At("7:00"), aggregator.IntervalStart);
			// 6:00: the in-range value 1 spans 6:15 to 7:00 (45 minutes).
			f.AssertDestAt("6:00", 45 * 60);
			// 7:00: the carried-forward 1 counts from 7:00 until 7:30 (30 minutes).
			f.AssertDestAt("7:00", 30 * 60, TimeValueFlags.Incomplete);
		});
		f.Step(3, "8:30", 1, _ =>
		{
			Assert.AreEqual(f.At("8:00"), aggregator.IntervalStart);
			f.AssertDestAt("7:00", 30 * 60);
			f.AssertDestAt("8:00", 0, TimeValueFlags.Incomplete);
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void CarryForwardAcrossSkippedIntervals()
	{
		using var f = new SeriesFixture(destConfig: SeriesFixture.DefaultHourlyDestConfig());
		using var aggregator = new DurationAggregator(f.Source, f.Dest, [(1, 1)]);
		aggregator.Initialize();

		f.Step(1, "6:15", 1, _ =>
		{
			f.AssertDestAt("6:00", 0, TimeValueFlags.Incomplete);
		});
		f.Step(2, "9:30", 0, _ =>
		{
			Assert.AreEqual(f.At("9:00"), aggregator.IntervalStart);
			f.AssertDestAt("6:00", 45 * 60);
			// The in-range value 1 carries across the skipped intervals, filling each full hour.
			f.AssertDestAt("7:00", 60 * 60);
			f.AssertDestAt("8:00", 60 * 60);
			f.AssertDestAt("9:00", 30 * 60, TimeValueFlags.Incomplete);
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void AggregateOutOfOrderRecordsWithinInterval()
	{
		using var f = new SeriesFixture(destConfig: SeriesFixture.DefaultHourlyDestConfig());
		using var aggregator = new DurationAggregator(f.Source, f.Dest, [(1, 1)]);
		aggregator.Initialize();

		f.Step(1, "6:00", 1, _ =>
		{
			f.AssertDestAt("6:00", 0, TimeValueFlags.Incomplete);
		});
		f.Step(2, "6:40", 0, _ =>
		{
			f.AssertDestAt("6:00", 40 * 60, TimeValueFlags.Incomplete);
		});
		// 6:20 (value 0) arrives after 6:40 (out of order) but within the same interval: the interval
		// restarts and the in-range span is recomputed, ending at 6:20 instead of 6:40.
		f.Step(3, "6:20", 0, _ =>
		{
			f.AssertDestAt("6:00", 20 * 60, TimeValueFlags.Incomplete);
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void FinishIntervalForcesCompletion()
	{
		using var f = new SeriesFixture(destConfig: SeriesFixture.DefaultHourlyDestConfig());
		using var aggregator = new DurationAggregator(f.Source, f.Dest, [(1, 1)]);
		aggregator.Initialize();

		f.Step(1, "6:15", 1, _ =>
		{
			Assert.AreEqual(f.At("6:00"), aggregator.IntervalStart);
			f.AssertDestAt("6:00", 0, TimeValueFlags.Incomplete);
		});
		aggregator.FinishInterval(f.At("7:00"));
		f.StepNoAdd(2, _ =>
		{
			Assert.AreEqual(f.At("7:00"), aggregator.IntervalStart);
			// 6:00 is finished: the in-range value 1 spans 6:15 to 7:00 (45 minutes).
			f.AssertDestAt("6:00", 45 * 60);
			// 7:00 opens with no in-range duration accrued yet (only materializes once completed).
			f.AssertDestAt("7:00", 0, TimeValueFlags.Incomplete);
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void AggregateDurationForSingleValue()
	{
		using var f = new SeriesFixture(destConfig: SeriesFixture.DefaultHourlyDestConfig());
		using var aggregator = new DurationAggregator(f.Source, f.Dest, [(1, 1)]);
		aggregator.Initialize();

		f.AddSourceRecord("6:00", 1);   // in range
		f.AddSourceRecord("6:20", 2);   // out of range
		f.AddSourceRecord("6:40", 1);   // in range
		f.AddSourceRecord("7:00", 0);   // finalizes 6:00

		// In range for 6:00 to 6:20 and 6:40 to 7:00 = 40 minutes.
		f.AssertDestAt("6:00", 40 * 60);
	}

	[TestMethod]
	public void AggregateDurationForFiniteRange()
	{
		using var f = new SeriesFixture(destConfig: SeriesFixture.DefaultHourlyDestConfig());
		using var aggregator = new DurationAggregator(f.Source, f.Dest, [(2, 5)]);
		aggregator.Initialize();

		f.AddSourceRecord("6:00", 2);   // in range (lower boundary, inclusive)
		f.AddSourceRecord("6:15", 5);   // in range (upper boundary, inclusive)
		f.AddSourceRecord("6:30", 6);   // out of range (above)
		f.AddSourceRecord("6:45", 1);   // out of range (below)
		f.AddSourceRecord("7:00", 0);   // finalizes 6:00

		// In range for 6:00 to 6:30 = 30 minutes.
		f.AssertDestAt("6:00", 30 * 60);
	}

	[TestMethod]
	public void AggregateDurationForOpenRange()
	{
		using var f = new SeriesFixture(destConfig: SeriesFixture.DefaultHourlyDestConfig());
		using var aggregator = new DurationAggregator(f.Source, f.Dest, [(5, double.PositiveInfinity)]);
		aggregator.Initialize();

		f.AddSourceRecord("6:00", 5);     // in range (boundary, inclusive)
		f.AddSourceRecord("6:20", 100);   // in range (well above)
		f.AddSourceRecord("6:40", 4.9);   // out of range (below)
		f.AddSourceRecord("7:00", 0);     // finalizes 6:00

		// In range for 6:00 to 6:40 = 40 minutes.
		f.AssertDestAt("6:00", 40 * 60);
	}

	[TestMethod]
	public void AggregateDurationForMultipleRanges()
	{
		using var f = new SeriesFixture(destConfig: SeriesFixture.DefaultHourlyDestConfig());
		using var aggregator = new DurationAggregator(f.Source, f.Dest, [(1, 1), (5, 7)]);
		aggregator.Initialize();

		f.AddSourceRecord("6:00", 1);   // in first range
		f.AddSourceRecord("6:15", 6);   // in second range
		f.AddSourceRecord("6:45", 3);   // out of range (between the two)
		f.AddSourceRecord("7:00", 0);   // finalizes 6:00

		// In range for 6:00 to 6:45 = 45 minutes.
		f.AssertDestAt("6:00", 45 * 60);
	}

	[TestMethod]
	public void IgnoreRecordOlderThanLength()
	{
		using var f = new SeriesFixture(destConfig: SeriesFixture.DefaultHourlyDestConfig());
		using var aggregator = new DurationAggregator(f.Source, f.Dest, [(1, 1)]);
		aggregator.Initialize();

		// Establish 15 minutes of value=1 starting at 10:15 (no second record yet, so dest at 10:00
		// is Incomplete with duration=0).
		f.AddSourceRecord("10:15", 1);
		f.AddSourceRecord("10:30", 5);
		Assert.AreEqual(f.At("10:00"), aggregator.IntervalStart);
		// 15 minutes of value=1 between 10:15 and 10:30.
		f.AssertDestAt("10:00", 15 * 60, TimeValueFlags.Incomplete);

		f.AddSourceRecord("-2.04:00", 1);

		Assert.AreEqual(f.At("10:00"), aggregator.IntervalStart);
		f.AssertDestAt("10:00", 15 * 60, TimeValueFlags.Incomplete);
	}

	[TestMethod]
	public void UpdatePastIntervalsWhenOutOfOrderEarlierTime()
	{
		// Establish state at 10:00 with value=1, then add an earlier in-window record at 5:15.
		// Aggregator rewinds IntervalStart to 5:00. Intermediate intervals 6:00 to 9:00 inherit the
		// rewind record's value: since value=1 matches the Eq1 trigger, each full hour gets
		// duration=3600 seconds.
		// Record times are deliberately a few minutes into each hour, NOT on the interval
		// boundary; otherwise the carry-forward of a previous interval's last value into the new
		// interval would not be exercised.
		using var f = new SeriesFixture(destConfig: SeriesFixture.DefaultHourlyDestConfig());
		using var aggregator = new DurationAggregator(f.Source, f.Dest, [(1, 1)]);
		aggregator.Initialize();

		f.AddSourceRecord("10:15", 1);
		f.AddSourceRecord("10:30", 5);
		Assert.AreEqual(f.At("10:00"), aggregator.IntervalStart);

		f.AddSourceRecord("5:15", 1);

		Assert.AreEqual(f.At("5:00"), aggregator.IntervalStart);
		// 5:00 holds the partial duration from 5:15 onward (45 minutes of value=1 until end of
		// 5:00 interval at 6:00).
		f.AssertDestAt("5:00", 45 * 60);
		// 6:00 to 9:00 forward-fill: full 3600s each because the carry-forward value=1 stays in range.
		f.AssertDestAt("6:00", 60 * 60);
		f.AssertDestAt("7:00", 60 * 60);
		f.AssertDestAt("8:00", 60 * 60);
		f.AssertDestAt("9:00", 60 * 60);
	}
}
