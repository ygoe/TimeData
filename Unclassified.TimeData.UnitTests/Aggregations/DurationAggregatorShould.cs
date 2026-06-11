using Unclassified.TimeData.Aggregations;
using Unclassified.TimeData.UnitTests.Helpers;
using static Unclassified.TimeData.UnitTests.Helpers.TestHelper;

namespace Unclassified.TimeData.UnitTests.Aggregations;

[TestClass]
public class DurationAggregatorShould
{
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
	public void AggregateSourceWithMinMaxValues()
	{
		// Same scenario as AggregateUnratedValues, but the source carries a deviating min/max range
		// around each main value. Duration maps only the main Value through its range list, so the
		// result is identical to AggregateUnratedValues; the min/max range is ignored. The ranges
		// are deliberately set so that the MinValue/MaxValue of the "active" records (value 1) fall
		// outside the [1, 1] active range: had the aggregator looked at them instead of Value,
		// those records would count as inactive and the durations would change.

		using var f = new SeriesFixture(SeriesFixture.DefaultHourlySourceConfigWithMinMax(), SeriesFixture.DefaultHourlyDestConfig());
		using var aggregator = new DurationAggregator(f.Source, f.Dest, [(1, 1)]);
		aggregator.Initialize();

		f.Step(1, "6:00", 1, -4, 6, _ =>
		{
			Assert.AreEqual(f.At("6:00"), aggregator.IntervalStart);
			f.AssertDestAt("6:00", 0, TimeValueFlags.Incomplete);
		});
		f.Step(2, "6:30", 0, -5, 5, _ =>
		{
			f.AssertDestAt("6:00", 30 * 60, TimeValueFlags.Incomplete);
		});
		f.Step(3, "7:00", 1, -4, 6, _ =>
		{
			Assert.AreEqual(f.At("7:00"), aggregator.IntervalStart);
			f.AssertDestAt("6:00", 30 * 60);
			f.AssertDestAt("7:00", 0, TimeValueFlags.Incomplete);
		});
		f.Step(4, "7:30", 1, -4, 6, _ =>
		{
			f.AssertDestAt("6:00", 30 * 60);   // Unchanged
			f.AssertDestAt("7:00", 30 * 60, TimeValueFlags.Incomplete);
		});
		f.Step(5, "8:00", 0, -5, 5, _ =>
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
			f.AssertDestEmptyAt("7:00");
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
	public void WriteProvisionalCurrentIntervalWhenRawSourceExtendsIntoIt()
	{
		// A higher-level downsampling aggregator that is connected to the raw-source aggregator
		// (via RawSourceAggregator) must still write a provisional value for its current
		// carry-forward-only interval, because the raw source proves data already covers that
		// interval's time. The "don't write the current interval" suppression only applies when
		// nothing covers the interval at all (no own record AND no raw-source extension).

		using var f = new SeriesFixture(destConfig: SeriesFixture.DefaultHourlyDestConfig());   // the higher-level aggregator under test
		using var g = new SeriesFixture(destConfig: SeriesFixture.DefaultHourlyDestConfig());   // a stand-in raw-source aggregator, only its LastSourceRecordTime matters
		using var rawAggregator = new DurationAggregator(g.Source, g.Dest, [(1, 1)]) { IsRawSourceAggregator = true };
		using var aggregator = new DurationAggregator(f.Source, f.Dest, [(1, 1)]);
		rawAggregator.Initialize();
		aggregator.Initialize();
		aggregator.RawSourceAggregator = rawAggregator;

		f.Step(1, "6:15", 1, _ =>
		{
			// A single record alone has no elapsed span yet, so the duration is 0 (Incomplete).
			f.AssertDestAt("6:00", 0, TimeValueFlags.Incomplete);
		});
		// The raw source has meanwhile advanced to 7:30, past the 7:00 interval start and beyond the
		// higher-level aggregator's own last source record (6:15).
		g.AddSourceRecord("7:30", 1);
		aggregator.FinishInterval(f.At("7:00"));
		f.StepNoAdd(2, _ =>
		{
			Assert.AreEqual(f.At("7:00"), aggregator.IntervalStart);
			// Unlike the plain carry-forward case (which would stay empty), the connected raw source
			// extends coverage into 7:00, so a provisional value is written. The in-range value 1
			// carried from the last source record (6:15) accrues until the raw source's latest time
			// (7:30): 75 minutes. (The span is measured from the carry-forward record's time, so it
			// reaches across the 7:00 interval boundary.) The interval is still Incomplete.
			f.AssertDestAt("7:00", 75 * 60, TimeValueFlags.Incomplete);
		});

		f.AssertAllStepsPassed();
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

		// Arrange
		using var f = new SeriesFixture(destConfig: SeriesFixture.DefaultHourlyDestConfig());
		using var aggregator = new DurationAggregator(f.Source, f.Dest, [(1, 1)]);
		aggregator.Initialize();

		f.AddSourceRecord("10:15", 1);
		// Just some pre-act assertions to verify the test setup
		Assert.AreEqual(f.At("10:00"), aggregator.IntervalStart);
		f.AssertDestAt("10:00", 0, TimeValueFlags.Incomplete);

		// Act
		f.AddSourceRecord("5:15", 1);

		// Assert
		Assert.AreEqual(f.At("5:00"), aggregator.IntervalStart);
		// 5:00 holds the partial duration from 5:15 onward (45 minutes of value=1 until end of
		// 5:00 interval at 6:00).
		f.AssertDestAt("5:00", 45 * 60);
		// 6:00 to 9:00 forward-fill: full 3600s each because the carry-forward value=1 stays in range.
		f.AssertDestAt("6:00", 60 * 60);
		f.AssertDestAt("7:00", 60 * 60);
		f.AssertDestAt("8:00", 60 * 60);
		f.AssertDestAt("9:00", 60 * 60);
		// 10:00 is recomputed by the rewind: the carry-forward value=1 covers 10:00 to 10:15
		// (15 minutes in range); 10:15 is the last source record so its own time carries no weight
		// yet. 10:15 still being the last record means the interval stays open and must keep its
		// Incomplete flag (adding an earlier record must not finish it).
		f.AssertDestAt("10:00", 15 * 60, TimeValueFlags.Incomplete);
	}

	[TestMethod]
	public void UpdatePastIntervalsWhenOutOfOrderEarlierTimeWithMultipleRecordsInLastInterval()
	{
		// Like UpdatePastIntervalsWhenOutOfOrderEarlierTime, but the recomputed (last) interval at
		// 10:00 holds TWO in-window records (10:15 and 10:30). This exercises the per-record
		// carry-forward loop in UpdateFollowingIntervals: the carried-forward value from before the
		// interval must fill only the gap before the FIRST record (10:00 to 10:15), not be re-added
		// for every record. The span between consecutive in-window records is already covered by
		// their own values.

		// Arrange
		using var f = new SeriesFixture(destConfig: SeriesFixture.DefaultHourlyDestConfig());
		using var aggregator = new DurationAggregator(f.Source, f.Dest, [(1, 1)]);
		aggregator.Initialize();

		f.AddSourceRecord("10:15", 1);
		f.AddSourceRecord("10:30", 5);
		// Just some pre-act assertions to verify the test setup: 10:15 (value=1, in range) covers
		// 10:15 to 10:30 = 15 minutes; 10:30 (value=5) is the last source record so it carries no
		// weight yet.
		Assert.AreEqual(f.At("10:00"), aggregator.IntervalStart);
		f.AssertDestAt("10:00", 15 * 60, TimeValueFlags.Incomplete);

		// Act
		f.AddSourceRecord("5:15", 1);

		// Assert
		Assert.AreEqual(f.At("5:00"), aggregator.IntervalStart);
		// 5:00 to 9:00 behave exactly as in the single-record test: the carry-forward value=1 from
		// 5:15 fills the partial 5:00 interval and the empty 6:00 to 9:00 intervals.
		f.AssertDestAt("5:00", 45 * 60);
		f.AssertDestAt("6:00", 60 * 60);
		f.AssertDestAt("7:00", 60 * 60);
		f.AssertDestAt("8:00", 60 * 60);
		f.AssertDestAt("9:00", 60 * 60);
		// 10:00 is recomputed by the rewind and now contains two in-window records:
		// - the carry-forward value=1 covers 10:00 to 10:15 (900s in range),
		// - 10:15 (value=1, in range) covers 10:15 to 10:30 (900s in range),
		// - 10:30 (value=5) is the last source record so its own time carries no weight yet.
		// Total in-range duration = 1800s. The carry value must NOT also be counted over the
		// 10:15 to 10:30 span (that would inflate the result to 3600s). 10:30 still being the last
		// record keeps the interval Incomplete.
		f.AssertDestAt("10:00", 30 * 60, TimeValueFlags.Incomplete);
	}

	[TestMethod]
	public void ConsiderValueRangesEqualWhenIdentical()
	{
		using var f = new SeriesFixture(destConfig: SeriesFixture.DefaultHourlyDestConfig());
		using var aggregator = new DurationAggregator(f.Source, f.Dest, [(1, 1)]);

		Assert.IsTrue(aggregator.AreValueRangesEqual([(1, 1)]));
	}

	[TestMethod]
	public void ConsiderValueRangesEqualRegardlessOfOrder()
	{
		// NormalizeValueRanges sorts by Min before comparing, so the same ranges in a different
		// order are considered equal.

		using var f = new SeriesFixture(destConfig: SeriesFixture.DefaultHourlyDestConfig());
		using var aggregator = new DurationAggregator(f.Source, f.Dest, [(5, 7), (1, 3)]);

		Assert.IsTrue(aggregator.AreValueRangesEqual([(1, 3), (5, 7)]));
	}

	[TestMethod]
	public void ConsiderOverlappingValueRangesEqualToTheirMergedForm()
	{
		// NormalizeValueRanges merges overlapping ranges, so the aggregator's two overlapping
		// ranges normalize to the single covering range it is compared against. This works in both
		// directions (own ranges and the other ranges are both normalized).

		using var f = new SeriesFixture(destConfig: SeriesFixture.DefaultHourlyDestConfig());
		using var aggregator = new DurationAggregator(f.Source, f.Dest, [(1, 5), (3, 8)]);

		Assert.IsTrue(aggregator.AreValueRangesEqual([(1, 8)]));

		using var aggregator2 = new DurationAggregator(f.Source, f.Dest, [(1, 8)]);
		Assert.IsTrue(aggregator2.AreValueRangesEqual([(1, 5), (3, 8)]));
	}

	[TestMethod]
	public void ConsiderAdjacentValueRangesEqualToTheirMergedForm()
	{
		// Touching ranges (the next Min equals the previous Max) are merged because the
		// non-overlap condition is strictly greater-than.

		using var f = new SeriesFixture(destConfig: SeriesFixture.DefaultHourlyDestConfig());
		using var aggregator = new DurationAggregator(f.Source, f.Dest, [(1, 5), (5, 10)]);

		Assert.IsTrue(aggregator.AreValueRangesEqual([(1, 10)]));
	}

	[TestMethod]
	public void ConsiderValueRangesUnequalWhenBoundariesDiffer()
	{
		using var f = new SeriesFixture(destConfig: SeriesFixture.DefaultHourlyDestConfig());
		using var aggregator = new DurationAggregator(f.Source, f.Dest, [(1, 5)]);

		Assert.IsFalse(aggregator.AreValueRangesEqual([(1, 6)]));
	}

	[TestMethod]
	public void ConsiderValueRangesUnequalWhenSeparatedByGap()
	{
		// A gap between the ranges (the next Min is strictly greater than the previous Max) keeps
		// them separate, so they do not merge into the single covering range.

		using var f = new SeriesFixture(destConfig: SeriesFixture.DefaultHourlyDestConfig());
		using var aggregator = new DurationAggregator(f.Source, f.Dest, [(1, 5), (6, 10)]);

		Assert.IsFalse(aggregator.AreValueRangesEqual([(1, 10)]));
	}

	[TestMethod]
	public void ConsiderValueRangesUnequalWhenCountDiffers()
	{
		using var f = new SeriesFixture(destConfig: SeriesFixture.DefaultHourlyDestConfig());
		using var aggregator = new DurationAggregator(f.Source, f.Dest, [(1, 5), (7, 10)]);

		Assert.IsFalse(aggregator.AreValueRangesEqual([(1, 5)]));
	}
}
