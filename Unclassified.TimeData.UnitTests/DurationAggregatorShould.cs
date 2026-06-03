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

	// TODO: Remove after reviewing above new tests
	//[TestMethod]
	public void Aggregate()
	{
		// Uses two destinations from one source: fixture covers the source + first dest; the
		// second dest is created locally with the same config.
		using var f = new SeriesFixture(destConfig: SeriesFixture.DefaultHourlyDestConfig());
		using var destGte5Series = new FixedTimeSeries(f.TempDir.FullName, "gte5_" + f.DestConfig.Interval.ToString(), f.DestConfig);
		var destEq1Series = f.Dest;

		using var aggregatorEq1 = new DurationAggregator(f.Source, destEq1Series, [(1, 1)]);
		using var aggregatorGte5 = new DurationAggregator(f.Source, destGte5Series, [(5, double.PositiveInfinity)]);
		aggregatorEq1.Initialize();
		aggregatorGte5.Initialize();
		destEq1Series.RecordAdded += OnRecordAdded;
		destGte5Series.RecordAdded += OnRecordAdded;

		TimeValue Eq1At(string timeStr) => destEq1Series.Get(f.At(timeStr));
		TimeValue Gte5At(string timeStr) => destGte5Series.Get(f.At(timeStr));

		f.Step(0, "6:00", 1, _ =>
		{
			Assert.AreEqual(f.At("6:00"), aggregatorEq1.IntervalStart);
			Assert.AreEqual(destGte5Series, lastEventSender);
			AssertRecordNoTime(new TimeValue(0, TimeValueFlags.Incomplete), Eq1At("6:00"));

			AssertRecordNoTime(new TimeValue(0, TimeValueFlags.Incomplete), lastAddedRecord);
			AssertRecordNoTime(new TimeValue(0, TimeValueFlags.Incomplete), Gte5At("6:00"));
		});
		f.Step(1, "6:06", 5, _ =>
		{
			Assert.AreEqual(f.At("6:00"), aggregatorEq1.IntervalStart);
			AssertRecordNoTime(new TimeValue(360, TimeValueFlags.Incomplete), Eq1At("6:00"));

			AssertRecordNoTime(new TimeValue(0, TimeValueFlags.Incomplete), Gte5At("6:00"));
		});
		f.Step(2, "7:00", 3, _ =>
		{
			Assert.AreEqual(f.At("7:00"), aggregatorEq1.IntervalStart);
			AssertRecordNoTime(new TimeValue(6 * 60), Eq1At("6:00"));
			AssertRecordNoTime(new TimeValue(0, TimeValueFlags.Incomplete), Eq1At("7:00"));

			AssertRecordNoTime(new TimeValue(54 * 60), Gte5At("6:00"));
			AssertRecordNoTime(new TimeValue(0, TimeValueFlags.Incomplete), Gte5At("7:00"));
		});
		f.Step(3, "7:30", 1, _ =>
		{
			Assert.AreEqual(f.At("7:00"), aggregatorEq1.IntervalStart);
			AssertRecordNoTime(new TimeValue(6 * 60), Eq1At("6:00"));
			AssertRecordNoTime(new TimeValue(0, TimeValueFlags.Incomplete), Eq1At("7:00"));

			AssertRecordNoTime(new TimeValue(54 * 60), Gte5At("6:00"));
			AssertRecordNoTime(new TimeValue(0, TimeValueFlags.Incomplete), Gte5At("7:00"));
		});
		f.Step(4, "8:00", 10, _ =>
		{
			Assert.AreEqual(f.At("8:00"), aggregatorEq1.IntervalStart);
			AssertRecordNoTime(new TimeValue(6 * 60), Eq1At("6:00"));
			AssertRecordNoTime(new TimeValue(30 * 60), Eq1At("7:00"));
			AssertRecordNoTime(new TimeValue(0, TimeValueFlags.Incomplete), Eq1At("8:00"));

			AssertRecordNoTime(new TimeValue(54 * 60), Gte5At("6:00"));
			AssertRecordNoTime(new TimeValue(0), Gte5At("7:00"));
			AssertRecordNoTime(new TimeValue(0, TimeValueFlags.Incomplete), Gte5At("8:00"));
		});
		// step 5: no asserts in original test
		f.Step(5, "8:15", 11, _ => { });
		f.Step(6, "8:30", 12, _ =>
		{
			Assert.AreEqual(f.At("8:00"), aggregatorEq1.IntervalStart);
			AssertRecordNoTime(new TimeValue(0, TimeValueFlags.Incomplete), Eq1At("8:00"));

			AssertRecordNoTime(new TimeValue(30 * 60, TimeValueFlags.Incomplete), Gte5At("8:00"));
		});
		f.Step(7, "8:30", 0, _ =>
		{
			Assert.AreEqual(f.At("8:00"), aggregatorEq1.IntervalStart);
			AssertRecordNoTime(new TimeValue(0, TimeValueFlags.Incomplete), Eq1At("8:00"));

			AssertRecordNoTime(new TimeValue(30 * 60, TimeValueFlags.Incomplete), Gte5At("8:00"));
		});
		f.Step(8, "8:15", 4, _ =>
		{
			Assert.AreEqual(f.At("8:00"), aggregatorEq1.IntervalStart);
			AssertRecordNoTime(new TimeValue(0, TimeValueFlags.Incomplete), Eq1At("8:00"));

			AssertRecordNoTime(new TimeValue(15 * 60, TimeValueFlags.Incomplete), Gte5At("8:00"));
		});
		f.Step(9, "8:45", 13, _ =>
		{
			Assert.AreEqual(f.At("8:00"), aggregatorEq1.IntervalStart);
			AssertRecordNoTime(new TimeValue(0, TimeValueFlags.Incomplete), Eq1At("8:00"));

			AssertRecordNoTime(new TimeValue(15 * 60, TimeValueFlags.Incomplete), Gte5At("8:00"));
		});
		f.Step(10, "9:15", 1, _ =>
		{
			Assert.AreEqual(f.At("9:00"), aggregatorEq1.IntervalStart);
			AssertRecordNoTime(new TimeValue(0), Eq1At("8:00"));
			AssertRecordNoTime(new TimeValue(0, TimeValueFlags.Incomplete), Eq1At("9:00"));

			AssertRecordNoTime(new TimeValue(30 * 60), Gte5At("8:00"));
			AssertRecordNoTime(new TimeValue(15 * 60, TimeValueFlags.Incomplete), Gte5At("9:00"));
		});
		f.Step(11, "9:30", 6, _ =>
		{
			Assert.AreEqual(f.At("9:00"), aggregatorEq1.IntervalStart);
			AssertRecordNoTime(new TimeValue(15 * 60, TimeValueFlags.Incomplete), Eq1At("9:00"));

			AssertRecordNoTime(new TimeValue(15 * 60, TimeValueFlags.Incomplete), Gte5At("9:00"));
		});
		f.Step(12, "13:30", 1, _ =>
		{
			Assert.AreEqual(f.At("13:00"), aggregatorEq1.IntervalStart);
			AssertRecordNoTime(new TimeValue(15 * 60), Eq1At("9:00"));
			AssertRecordNoTime(new TimeValue(0), Eq1At("10:00"));
			AssertRecordNoTime(new TimeValue(0), Eq1At("11:00"));
			AssertRecordNoTime(new TimeValue(0), Eq1At("12:00"));
			AssertRecordNoTime(new TimeValue(0, TimeValueFlags.Incomplete), Eq1At("13:00"));
			Assert.IsTrue(Eq1At("14:00").IsEmpty);

			AssertRecordNoTime(new TimeValue(45 * 60), Gte5At("9:00"));
			AssertRecordNoTime(new TimeValue(60 * 60), Gte5At("10:00"));
			AssertRecordNoTime(new TimeValue(60 * 60), Gte5At("11:00"));
			AssertRecordNoTime(new TimeValue(60 * 60), Gte5At("12:00"));
			AssertRecordNoTime(new TimeValue(30 * 60, TimeValueFlags.Incomplete), Gte5At("13:00"));
			Assert.IsTrue(Gte5At("14:00").IsEmpty);
		});
		f.Step(13, "14:00", 5, _ =>
		{
			Assert.AreEqual(f.At("14:00"), aggregatorEq1.IntervalStart);
			AssertRecordNoTime(new TimeValue(0), Eq1At("12:00"));
			AssertRecordNoTime(new TimeValue(30 * 60), Eq1At("13:00"));
			AssertRecordNoTime(new TimeValue(0, TimeValueFlags.Incomplete), Eq1At("14:00"));

			AssertRecordNoTime(new TimeValue(60 * 60), Gte5At("12:00"));
			AssertRecordNoTime(new TimeValue(30 * 60), Gte5At("13:00"));
			AssertRecordNoTime(new TimeValue(0, TimeValueFlags.Incomplete), Gte5At("14:00"));
		});
		f.Step(14, "10:12", 1, _ =>
		{
			Assert.AreEqual(f.At("10:00"), aggregatorEq1.IntervalStart);
			AssertRecordNoTime(new TimeValue(48 * 60), Eq1At("10:00"));
			AssertRecordNoTime(new TimeValue(60 * 60), Eq1At("11:00"));
			AssertRecordNoTime(new TimeValue(60 * 60), Eq1At("12:00"));
			AssertRecordNoTime(new TimeValue(60 * 60), Eq1At("13:00"));

			AssertRecordNoTime(new TimeValue(12 * 60), Gte5At("10:00"));
			AssertRecordNoTime(new TimeValue(0), Gte5At("11:00"));
			AssertRecordNoTime(new TimeValue(0), Gte5At("12:00"));
			AssertRecordNoTime(new TimeValue(0), Gte5At("13:00"));
		});
		f.Step(15, "15:45", 14, _ =>
		{
			Assert.AreEqual(f.At("15:00"), aggregatorEq1.IntervalStart);
			AssertRecordNoTime(new TimeValue(60 * 60), Eq1At("13:00"));
			AssertRecordNoTime(new TimeValue(0), Eq1At("14:00"));
			AssertRecordNoTime(new TimeValue(0, TimeValueFlags.Incomplete), Eq1At("15:00"));

			AssertRecordNoTime(new TimeValue(0), Gte5At("13:00"));
			AssertRecordNoTime(new TimeValue(60 * 60), Gte5At("14:00"));
			AssertRecordNoTime(new TimeValue(45 * 60, TimeValueFlags.Incomplete), Gte5At("15:00"));
		});

		f.AssertAllStepsPassed();

		destGte5Series.RecordAdded -= OnRecordAdded;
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

	// TODO: Remove after reviewing above new tests
	//[TestMethod]
	public void AggregateWithMissing()
	{
		using var f = new SeriesFixture(destConfig: SeriesFixture.DefaultHourlyDestConfig());

		using var aggregator = new DurationAggregator(f.Source, f.Dest, [(1, 1)]);
		aggregator.Initialize();

		f.Step(0, "6:00", 1, _ =>
		{
			Assert.AreEqual(f.At("6:00"), aggregator.IntervalStart);
			f.AssertDestAt("6:00", 0, TimeValueFlags.Incomplete);
		});
		f.Step(1, "6:06", 1, TimeValueFlags.Missing, _ =>
		{
			Assert.AreEqual(f.At("6:00"), aggregator.IntervalStart);
			f.AssertDestAt("6:00", 6 * 60, TimeValueFlags.Incomplete);
		});
		f.Step(2, "6:30", 1, _ =>
		{
			Assert.AreEqual(f.At("6:00"), aggregator.IntervalStart);
			f.AssertDestAt("6:00", 6 * 60, TimeValueFlags.Incomplete);
		});
		f.Step(3, "7:30", 1, _ =>
		{
			Assert.AreEqual(f.At("7:00"), aggregator.IntervalStart);
			// 6:00 contained a missing record (6:06), so it stays Incomplete even when finished
			f.AssertDestAt("6:00", 36 * 60, TimeValueFlags.Incomplete);
			f.AssertDestAt("7:00", 30 * 60, TimeValueFlags.Incomplete);
		});
		f.Step(4, "8:00", 1, TimeValueFlags.Missing, _ =>
		{
			Assert.AreEqual(f.At("8:00"), aggregator.IntervalStart);
			f.AssertDestAt("7:00", 60 * 60);
			// 8:00 has only a missing record, so the whole interval is missing
			// TODO: But it's not finished yet, so it really should be either Incomplete (like we know it will be incomplete in the end) or Empty (like there's nothing to say right now)
			f.AssertDestMissingAt("8:00");
		});
		f.Step(5, "8:15", 1, _ =>
		{
			Assert.AreEqual(f.At("8:00"), aggregator.IntervalStart);
			f.AssertDestAt("8:00", 0, TimeValueFlags.Incomplete);
		});
		f.Step(6, "8:45", 1, TimeValueFlags.Missing, _ =>
		{
			Assert.AreEqual(f.At("8:00"), aggregator.IntervalStart);
			f.AssertDestAt("8:00", 30 * 60, TimeValueFlags.Incomplete);
		});
		f.Step(7, "10:15", 1, _ =>
		{
			Assert.AreEqual(f.At("10:00"), aggregator.IntervalStart);
			// 8:00 contained a missing record (8:45), so it stays Incomplete even when finished
			f.AssertDestAt("8:00", 30 * 60, TimeValueFlags.Incomplete);
			// 9:00 only carries the missing 8:45 forward, so the whole interval is missing
			// TODO: Same as above
			f.AssertDestMissingAt("9:00");
			f.AssertDestAt("10:00", 0, TimeValueFlags.Incomplete);
		});

		f.AssertAllStepsPassed();
	}

	// TODO: Remove after reviewing above new tests
	//[TestMethod]
	public void AggregateWithRatingsAndFlags()
	{
		using var f = new SeriesFixture(destConfig: SeriesFixture.DefaultHourlyDestConfig());

		using var aggregator = new DurationAggregator(f.Source, f.Dest, [(1, 1)]);
		aggregator.Initialize();

		// NOTE: Rating flags (Good/Warning/Error/Implausible) are not preserved by the
		// DurationAggregator because its result is not the source values but the source times and the
		// flags only apply to the values, not the times. The only exception is Missing: a missing
		// source value means the value during that time is unknown, so the interval is marked
		// Incomplete (or Missing if every record is missing).
		f.Step(0, "6:00", 1, _ => f.AssertDestAt("6:00", 0, TimeValueFlags.Incomplete));
		f.Step(1, "6:06", 1, TimeValueFlags.Good, _ => f.AssertDestAt("6:00", 6 * 60, TimeValueFlags.Incomplete));
		f.Step(2, "6:12", 1, TimeValueFlags.Missing, _ => f.AssertDestAt("6:00", 12 * 60, TimeValueFlags.Incomplete));
		f.Step(3, "6:30", 1, TimeValueFlags.Error, _ => f.AssertDestAt("6:00", 12 * 60, TimeValueFlags.Incomplete));
		f.Step(4, "6:45", 1, TimeValueFlags.Warning, _ => f.AssertDestAt("6:00", 27 * 60, TimeValueFlags.Incomplete));
		f.Step(5, "7:10", 1, _ =>
		{
			// 6:00 contained a missing record (6:12), so it stays Incomplete even when finished
			f.AssertDestAt("6:00", 42 * 60, TimeValueFlags.Incomplete);
			f.AssertDestAt("7:00", 10 * 60, TimeValueFlags.Incomplete);
		});
		f.Step(6, "7:20", 1, TimeValueFlags.Incomplete, _ => f.AssertDestAt("7:00", 20 * 60, TimeValueFlags.Incomplete));
		f.Step(7, "7:30", 1, _ => f.AssertDestAt("7:00", 30 * 60, TimeValueFlags.Incomplete));
		f.Step(8, "8:00", 1, _ =>
		{
			f.AssertDestAt("7:00", 60 * 60);
			f.AssertDestAt("8:00", 0, TimeValueFlags.Incomplete);
		});
		f.Step(9, "8:10", 1, TimeValueFlags.Implausible, _ => f.AssertDestAt("8:00", 10 * 60, TimeValueFlags.Incomplete));
		f.Step(10, "10:15", 1, _ =>
		{
			f.AssertDestAt("8:00", 60 * 60);
			f.AssertDestAt("9:00", 60 * 60);
			f.AssertDestAt("10:00", 15 * 60, TimeValueFlags.Incomplete);
		});

		f.AssertAllStepsPassed();
	}
}
