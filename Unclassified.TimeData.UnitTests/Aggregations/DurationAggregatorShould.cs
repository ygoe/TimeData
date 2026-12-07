using Unclassified.TimeData.Aggregations;
using static Unclassified.TimeData.UnitTests.TestSupport.TestHelper;

namespace Unclassified.TimeData.UnitTests.Aggregations;

/// <summary>
/// Tests for behavior specific to <see cref="DurationAggregator"/>.
/// </summary>
[TestClass]
public class DurationAggregatorShould
{
	/// <summary>
	/// Checks that unrated values give each interval the time spent in the value range,
	/// Provisional until the interval is finished.
	/// </summary>
	[TestMethod]
	public void AggregateUnratedValues()
	{
		using var f = new SeriesFixture(destConfig: SeriesFixture.DefaultHourlyDestConfig());
		using var aggregator = new DurationAggregator(f.Source, f.Dest) { ValueRanges = [(1, 1)] };
		aggregator.Initialize();
		f.CaptureDestEvents();

		f.Step(1, "6:00", 1, _ =>
		{
			Assert.AreEqual(f.At("6:00"), aggregator.IntervalStart);
			f.AssertDestAt("6:00", 0, TimeValueFlags.Provisional);
			// Test aggregator's RecordAdded event
			Assert.AreEqual(f.Dest, f.LastEventSender);
			AssertRecordNoTime(new TimeValue(0, TimeValueFlags.Provisional), f.LastAddedRecord);
		});
		f.Step(2, "6:30", 0, _ =>
		{
			f.AssertDestAt("6:00", 30 * 60, TimeValueFlags.Provisional);
			// Test aggregator's RecordAdded event
			AssertRecordNoTime(new TimeValue(30 * 60, TimeValueFlags.Provisional), f.LastAddedRecord);
		});
		f.Step(3, "7:00", 1, _ =>
		{
			Assert.AreEqual(f.At("7:00"), aggregator.IntervalStart);
			f.AssertDestAt("6:00", 30 * 60);
			f.AssertDestAt("7:00", 0, TimeValueFlags.Provisional);
		});
		f.Step(4, "7:30", 1, _ =>
		{
			f.AssertDestAt("6:00", 30 * 60);   // Unchanged
			f.AssertDestAt("7:00", 30 * 60, TimeValueFlags.Provisional);
		});
		f.Step(5, "8:00", 0, _ =>
		{
			Assert.AreEqual(f.At("8:00"), aggregator.IntervalStart);
			f.AssertDestAt("7:00", 60 * 60);
			f.AssertDestAt("8:00", 0, TimeValueFlags.Provisional);
		});

		f.AssertAllStepsPassed();
	}

	/// <summary>
	/// Same scenario as <see cref="AggregateUnratedValues"/>, but the source carries a deviating
	/// min/max range around each main value. Duration maps only the main Value through its range
	/// list, so the result is identical; the min/max range is ignored. The ranges are deliberately
	/// set so the active records' MinValue/MaxValue fall outside the [1, 1] active range: had the
	/// aggregator read them instead of Value, those records would count as inactive and the
	/// durations would change.
	/// </summary>
	[TestMethod]
	public void AggregateSourceWithMinMaxValues()
	{
		using var f = new SeriesFixture(
			SeriesFixture.DefaultHourlySourceConfigWithMinMax(),
			SeriesFixture.DefaultHourlyDestConfigWithMinMax());
		using var aggregator = new DurationAggregator(f.Source, f.Dest) { ValueRanges = [(1, 1)] };
		aggregator.Initialize();

		f.Step(1, "6:00", 1, -4, 6, _ =>
		{
			Assert.AreEqual(f.At("6:00"), aggregator.IntervalStart);
			f.AssertDestAtWithMinMax("6:00", 0, 0, 0, TimeValueFlags.Provisional);
		});
		f.Step(2, "6:30", 0, -5, 5, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 30 * 60, 30 * 60, 30 * 60, TimeValueFlags.Provisional);
		});
		f.Step(3, "7:00", 1, -4, 6, _ =>
		{
			Assert.AreEqual(f.At("7:00"), aggregator.IntervalStart);
			f.AssertDestAtWithMinMax("6:00", 30 * 60, 30 * 60, 30 * 60);
			f.AssertDestAtWithMinMax("7:00", 0, 0, 0, TimeValueFlags.Provisional);
		});
		f.Step(4, "7:30", 1, -4, 6, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 30 * 60, 30 * 60, 30 * 60);   // Unchanged
			f.AssertDestAtWithMinMax("7:00", 30 * 60, 30 * 60, 30 * 60, TimeValueFlags.Provisional);
		});
		f.Step(5, "8:00", 0, -5, 5, _ =>
		{
			Assert.AreEqual(f.At("8:00"), aggregator.IntervalStart);
			f.AssertDestAtWithMinMax("7:00", 60 * 60, 60 * 60, 60 * 60);
			f.AssertDestAtWithMinMax("8:00", 0, 0, 0, TimeValueFlags.Provisional);
		});

		f.AssertAllStepsPassed();
	}

	/// <summary>
	/// Duration ignores rating flags (except Missing) entirely (the result is a time, not a value);
	/// only the in-range duration accrues.
	/// </summary>
	[TestMethod]
	public void AggregateRatedValues()
	{
		using var f = new SeriesFixture(destConfig: SeriesFixture.DefaultHourlyDestConfig());
		using var aggregator = new DurationAggregator(f.Source, f.Dest) { ValueRanges = [(1, 1)] };
		aggregator.Initialize();

		f.Step(1, "6:00", 1, _ =>
		{
			f.AssertDestAt("6:00", 0, TimeValueFlags.Provisional);
		});
		f.Step(2, "6:15", 1, TimeValueFlags.Good, _ =>
		{
			f.AssertDestAt("6:00", 15 * 60, TimeValueFlags.Provisional);
		});
		f.Step(3, "6:30", 1, TimeValueFlags.Error, _ =>
		{
			f.AssertDestAt("6:00", 30 * 60, TimeValueFlags.Provisional);
		});
		f.Step(4, "6:45", 1, TimeValueFlags.Warning, _ =>
		{
			f.AssertDestAt("6:00", 45 * 60, TimeValueFlags.Provisional);
		});
		f.Step(5, "7:00", 1, _ =>
		{
			f.AssertDestAt("6:00", 60 * 60);
			f.AssertDestAt("7:00", 0, TimeValueFlags.Provisional);
		});

		f.AssertAllStepsPassed();
	}

	/// <summary>
	/// Duration also ignores Implausible and a source-provided Incomplete flag; so the finished
	/// interval carries none.
	/// </summary>
	[TestMethod]
	public void AggregateValuesWithOtherFlags()
	{
		using var f = new SeriesFixture(destConfig: SeriesFixture.DefaultHourlyDestConfig());
		using var aggregator = new DurationAggregator(f.Source, f.Dest) { ValueRanges = [(1, 1)] };
		aggregator.Initialize();

		f.Step(1, "6:00", 1, _ =>
		{
			f.AssertDestAt("6:00", 0, TimeValueFlags.Provisional);
		});
		f.Step(2, "6:15", 1, TimeValueFlags.Implausible, _ =>
		{
			f.AssertDestAt("6:00", 15 * 60, TimeValueFlags.Provisional);
		});
		f.Step(3, "6:30", 1, TimeValueFlags.Incomplete, _ =>
		{
			f.AssertDestAt("6:00", 30 * 60, TimeValueFlags.Provisional);
		});
		f.Step(4, "7:00", 1, _ =>
		{
			f.AssertDestAt("6:00", 60 * 60);
			f.AssertDestAt("7:00", 0, TimeValueFlags.Provisional);
		});

		f.AssertAllStepsPassed();
	}

	/// <summary>
	/// Checks that the time from a missing record to the next valid one is left out of the duration
	/// and marks the interval Incomplete.
	/// </summary>
	[TestMethod]
	public void AggregateWithMissingRecordInInterval()
	{
		using var f = new SeriesFixture(destConfig: SeriesFixture.DefaultHourlyDestConfig());
		using var aggregator = new DurationAggregator(f.Source, f.Dest) { ValueRanges = [(1, 1)] };
		aggregator.Initialize();

		f.Step(1, "6:00", 1, _ =>
		{
			f.AssertDestAt("6:00", 0, TimeValueFlags.Provisional);
		});
		// The span from the missing record (6:30) until the next valid record (6:45) is not counted
		// because the value is unknown there; the interval is marked Incomplete.
		f.Step(2, "6:30", 1, TimeValueFlags.Missing, _ =>
		{
			f.AssertDestAt("6:00", 30 * 60, TimeValueFlags.Incomplete | TimeValueFlags.Provisional);
		});
		f.Step(3, "6:45", 1, _ =>
		{
			f.AssertDestAt("6:00", 30 * 60, TimeValueFlags.Incomplete | TimeValueFlags.Provisional);
		});
		f.Step(4, "7:00", 1, _ =>
		{
			f.AssertDestAt("6:00", 45 * 60, TimeValueFlags.Incomplete);
		});

		f.AssertAllStepsPassed();
	}

	/// <summary>
	/// Checks that an interval with only missing records is marked Missing.
	/// </summary>
	[TestMethod]
	public void MarkIntervalMissingWhenAllRecordsMissing()
	{
		using var f = new SeriesFixture(destConfig: SeriesFixture.DefaultHourlyDestConfig());
		using var aggregator = new DurationAggregator(f.Source, f.Dest) { ValueRanges = [(1, 1)] };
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
			f.AssertDestAt("7:00", 0, TimeValueFlags.Provisional);
		});

		f.AssertAllStepsPassed();
	}

	/// <summary>
	/// Checks that a missing last record of an interval marks the following intervals without
	/// records Missing.
	/// </summary>
	[TestMethod]
	public void CarryMissingForwardToFollowingIntervals()
	{
		using var f = new SeriesFixture(destConfig: SeriesFixture.DefaultHourlyDestConfig());
		using var aggregator = new DurationAggregator(f.Source, f.Dest) { ValueRanges = [(1, 1)] };
		aggregator.Initialize();

		f.Step(1, "6:00", 1, _ =>
		{
			f.AssertDestAt("6:00", 0, TimeValueFlags.Provisional);
		});
		f.Step(2, "6:30", 1, TimeValueFlags.Missing, _ =>
		{
			f.AssertDestAt("6:00", 30 * 60, TimeValueFlags.Incomplete | TimeValueFlags.Provisional);
		});
		f.Step(3, "9:00", 1, _ =>
		{
			Assert.AreEqual(f.At("9:00"), aggregator.IntervalStart);
			f.AssertDestAt("6:00", 30 * 60, TimeValueFlags.Incomplete);
			f.AssertDestMissingAt("7:00");
			f.AssertDestMissingAt("8:00");
			f.AssertDestAt("9:00", 0, TimeValueFlags.Provisional);
		});

		f.AssertAllStepsPassed();
	}

	/// <summary>
	/// Checks that the previous interval's last value is carried into the next interval and counts
	/// towards its duration until the interval's first record.
	/// </summary>
	[TestMethod]
	public void CarryForwardFromPreviousInterval()
	{
		using var f = new SeriesFixture(destConfig: SeriesFixture.DefaultHourlyDestConfig());
		using var aggregator = new DurationAggregator(f.Source, f.Dest) { ValueRanges = [(1, 1)] };
		aggregator.Initialize();

		f.Step(1, "6:15", 1, _ =>
		{
			f.AssertDestAt("6:00", 0, TimeValueFlags.Provisional);
		});
		f.Step(2, "7:30", 0, _ =>
		{
			Assert.AreEqual(f.At("7:00"), aggregator.IntervalStart);
			// 6:00: the in-range value 1 spans 6:15 to 7:00 (45 minutes).
			f.AssertDestAt("6:00", 45 * 60);
			// 7:00: the carried-forward 1 counts from 7:00 until 7:30 (30 minutes).
			f.AssertDestAt("7:00", 30 * 60, TimeValueFlags.Provisional);
		});
		f.Step(3, "8:30", 1, _ =>
		{
			Assert.AreEqual(f.At("8:00"), aggregator.IntervalStart);
			f.AssertDestAt("7:00", 30 * 60);
			f.AssertDestAt("8:00", 0, TimeValueFlags.Provisional);
		});

		f.AssertAllStepsPassed();
	}

	/// <summary>
	/// Checks that the last value is carried forward through the intervals without records into the
	/// next interval with a record.
	/// </summary>
	[TestMethod]
	public void CarryForwardAcrossSkippedIntervals()
	{
		using var f = new SeriesFixture(destConfig: SeriesFixture.DefaultHourlyDestConfig());
		using var aggregator = new DurationAggregator(f.Source, f.Dest) { ValueRanges = [(1, 1)] };
		aggregator.Initialize();

		f.Step(1, "6:15", 1, _ =>
		{
			f.AssertDestAt("6:00", 0, TimeValueFlags.Provisional);
		});
		f.Step(2, "9:30", 0, _ =>
		{
			Assert.AreEqual(f.At("9:00"), aggregator.IntervalStart);
			f.AssertDestAt("6:00", 45 * 60);
			// The in-range value 1 carries across the skipped intervals, filling each full hour.
			f.AssertDestAt("7:00", 60 * 60);
			f.AssertDestAt("8:00", 60 * 60);
			f.AssertDestAt("9:00", 30 * 60, TimeValueFlags.Provisional);
		});

		f.AssertAllStepsPassed();
	}

	/// <summary>
	/// Checks that a record added out of order or replaced within the current interval recomputes
	/// the interval from all its records.
	/// </summary>
	[TestMethod]
	public void AggregateOutOfOrderRecordsWithinInterval()
	{
		using var f = new SeriesFixture(destConfig: SeriesFixture.DefaultHourlyDestConfig());
		using var aggregator = new DurationAggregator(f.Source, f.Dest) { ValueRanges = [(1, 1)] };
		aggregator.Initialize();

		f.Step(1, "6:00", 1, _ =>
		{
			f.AssertDestAt("6:00", 0, TimeValueFlags.Provisional);
		});
		f.Step(2, "6:40", 0, _ =>
		{
			f.AssertDestAt("6:00", 40 * 60, TimeValueFlags.Provisional);
		});
		// 6:20 (value 0) arrives after 6:40 (out of order) but within the same interval: the
		// interval restarts and the in-range span is recomputed, ending at 6:20 instead of 6:40.
		f.Step(3, "6:20", 0, _ =>
		{
			f.AssertDestAt("6:00", 20 * 60, TimeValueFlags.Provisional);
		});
		// Replace the 6:20 out-of-range value (0) with an in-range value (1): the in-range span no
		// longer ends at 6:20 but extends to 6:40, proving the old 6:20 value is erased.
		f.Step(4, "6:20", 1, _ =>
		{
			f.AssertDestAt("6:00", 40 * 60, TimeValueFlags.Provisional);
		});

		f.AssertAllStepsPassed();
	}

	/// <summary>
	/// Checks that FinishInterval finishes the current interval without a new record and writes no
	/// record for the next interval.
	/// </summary>
	[TestMethod]
	public void FinishIntervalForcesCompletion()
	{
		using var f = new SeriesFixture(destConfig: SeriesFixture.DefaultHourlyDestConfig());
		using var aggregator = new DurationAggregator(f.Source, f.Dest) { ValueRanges = [(1, 1)] };
		aggregator.Initialize();

		f.Step(1, "6:15", 1, _ =>
		{
			Assert.AreEqual(f.At("6:00"), aggregator.IntervalStart);
			f.AssertDestAt("6:00", 0, TimeValueFlags.Provisional);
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

	/// <summary>
	/// Duration carries the last value forward (FillsEmptyIntervals is true), so FinishInterval
	/// over an abandoned source fills every interval in the gap from that carried-forward value
	/// rather than leaving them empty, and advances the state to the target interval.
	/// </summary>
	[TestMethod]
	public void FinishIntervalFillsEmptyGapForAbandonedSource()
	{
		using var f = new SeriesFixture(destConfig: SeriesFixture.DefaultHourlyDestConfig());
		using var aggregator = new DurationAggregator(f.Source, f.Dest) { ValueRanges = [(0, 100)] };
		aggregator.Initialize();

		f.AddSourceRecord("6:00", 10);
		aggregator.FinishInterval(f.At("10:00"));

		// The in-range value carries forward, so every full hour in the gap accumulates a full hour
		// of in-range duration; the target interval is opened but holds no data of its own yet.
		Assert.AreEqual(f.At("10:00"), aggregator.IntervalStart);
		f.AssertDestAt("6:00", 60 * 60);
		f.AssertDestAt("7:00", 60 * 60);
		f.AssertDestAt("8:00", 60 * 60);
		f.AssertDestAt("9:00", 60 * 60);
		f.AssertDestEmptyAt("10:00");
	}

	/// <summary>
	/// Checks that a range of a single value counts only the time spent at exactly that value.
	/// </summary>
	[TestMethod]
	public void AggregateDurationForSingleValue()
	{
		using var f = new SeriesFixture(destConfig: SeriesFixture.DefaultHourlyDestConfig());
		using var aggregator = new DurationAggregator(f.Source, f.Dest) { ValueRanges = [(1, 1)] };
		aggregator.Initialize();

		f.AddSourceRecord("6:00", 1);   // in range
		f.AddSourceRecord("6:20", 2);   // out of range
		f.AddSourceRecord("6:40", 1);   // in range
		f.AddSourceRecord("7:00", 0);   // finalizes 6:00

		// In range for 6:00 to 6:20 and 6:40 to 7:00 = 40 minutes.
		f.AssertDestAt("6:00", 40 * 60);
	}

	/// <summary>
	/// Checks that a finite range counts the time spent within it, including both boundaries.
	/// </summary>
	[TestMethod]
	public void AggregateDurationForFiniteRange()
	{
		using var f = new SeriesFixture(destConfig: SeriesFixture.DefaultHourlyDestConfig());
		using var aggregator = new DurationAggregator(f.Source, f.Dest) { ValueRanges = [(2, 5)] };
		aggregator.Initialize();

		f.AddSourceRecord("6:00", 2);   // in range (lower boundary, inclusive)
		f.AddSourceRecord("6:15", 5);   // in range (upper boundary, inclusive)
		f.AddSourceRecord("6:30", 6);   // out of range (above)
		f.AddSourceRecord("6:45", 1);   // out of range (below)
		f.AddSourceRecord("7:00", 0);   // finalizes 6:00

		// In range for 6:00 to 6:30 = 30 minutes.
		f.AssertDestAt("6:00", 30 * 60);
	}

	/// <summary>
	/// Checks that a range open towards infinity counts the time spent at or above its lower
	/// boundary.
	/// </summary>
	[TestMethod]
	public void AggregateDurationForOpenRange()
	{
		using var f = new SeriesFixture(destConfig: SeriesFixture.DefaultHourlyDestConfig());
		using var aggregator = new DurationAggregator(f.Source, f.Dest) { ValueRanges = [(5, double.PositiveInfinity)] };
		aggregator.Initialize();

		f.AddSourceRecord("6:00", 5);     // in range (boundary, inclusive)
		f.AddSourceRecord("6:20", 100);   // in range (well above)
		f.AddSourceRecord("6:40", 4.9);   // out of range (below)
		f.AddSourceRecord("7:00", 0);     // finalizes 6:00

		// In range for 6:00 to 6:40 = 40 minutes.
		f.AssertDestAt("6:00", 40 * 60);
	}

	/// <summary>
	/// Checks that with several ranges the time spent in any of them counts, but not the time
	/// between them.
	/// </summary>
	[TestMethod]
	public void AggregateDurationForMultipleRanges()
	{
		using var f = new SeriesFixture(destConfig: SeriesFixture.DefaultHourlyDestConfig());
		using var aggregator = new DurationAggregator(f.Source, f.Dest) { ValueRanges = [(1, 1), (5, 7)] };
		aggregator.Initialize();

		f.AddSourceRecord("6:00", 1);   // in first range
		f.AddSourceRecord("6:15", 6);   // in second range
		f.AddSourceRecord("6:45", 3);   // out of range (between the two)
		f.AddSourceRecord("7:00", 0);   // finalizes 6:00

		// In range for 6:00 to 6:45 = 45 minutes.
		f.AssertDestAt("6:00", 45 * 60);
	}

	/// <summary>
	/// A higher-level aggregator connected to its raw-source aggregator (via RawSourceAggregator)
	/// must still write a provisional value for a carry-forward-only current interval when the raw
	/// source proves data already covers that interval's time. The "don't write the current
	/// interval" suppression applies only when nothing covers the interval at all (no own record
	/// and no raw-source extension).
	/// </summary>
	[TestMethod]
	public void WriteProvisionalCurrentIntervalWhenRawSourceExtendsIntoIt()
	{
		using var f = new SeriesFixture(destConfig: SeriesFixture.DefaultHourlyDestConfig());   // the higher-level aggregator under test
		using var g = new SeriesFixture(destConfig: SeriesFixture.DefaultHourlyDestConfig());   // a stand-in raw-source aggregator, only its LastSourceRecordTime matters
		using var rawAggregator = new DurationAggregator(g.Source, g.Dest) { ValueRanges = [(1, 1)], IsRawSourceAggregator = true };
		using var aggregator = new DurationAggregator(f.Source, f.Dest) { ValueRanges = [(1, 1)] };
		rawAggregator.Initialize();
		aggregator.Initialize();
		aggregator.RawSourceAggregator = rawAggregator;

		f.Step(1, "6:15", 1, _ =>
		{
			// A single record alone has no elapsed span yet, so the duration is 0 (Provisional).
			f.AssertDestAt("6:00", 0, TimeValueFlags.Provisional);
		});
		// The raw source has meanwhile advanced to 7:30, past the 7:00 interval start and beyond
		// the higher-level aggregator's own last source record (6:15).
		g.AddSourceRecord("7:30", 1);
		aggregator.FinishInterval(f.At("7:00"));
		f.StepNoAdd(2, _ =>
		{
			Assert.AreEqual(f.At("7:00"), aggregator.IntervalStart);
			// Unlike the plain carry-forward case (which would stay empty), the connected raw
			// source extends coverage into 7:00, so a provisional value is written. The in-range
			// value 1 carried from the last source record (6:15) accrues until the raw source's
			// latest time (7:30): 75 minutes. (The span is measured from the carry-forward record's
			// time, so it reaches across the 7:00 interval boundary.) The interval is still
			// Provisional.
			f.AssertDestAt("7:00", 75 * 60, TimeValueFlags.Provisional);
		});

		f.AssertAllStepsPassed();
	}

	/// <summary>
	/// Checks that a record older than the destination's length is ignored and leaves the current
	/// interval unchanged.
	/// </summary>
	[TestMethod]
	public void IgnoreRecordOlderThanLength()
	{
		using var f = new SeriesFixture(destConfig: SeriesFixture.DefaultHourlyDestConfig());
		using var aggregator = new DurationAggregator(f.Source, f.Dest) { ValueRanges = [(1, 1)] };
		aggregator.Initialize();

		// Establish 15 minutes of value=1 starting at 10:15 (no second record yet, so dest at 10:00
		// is Provisional with duration=0).
		f.AddSourceRecord("10:15", 1);
		f.AddSourceRecord("10:30", 5);
		Assert.AreEqual(f.At("10:00"), aggregator.IntervalStart);
		// 15 minutes of value=1 between 10:15 and 10:30.
		f.AssertDestAt("10:00", 15 * 60, TimeValueFlags.Provisional);

		f.AddSourceRecord("-2.04:00", 1);

		Assert.AreEqual(f.At("10:00"), aggregator.IntervalStart);
		f.AssertDestAt("10:00", 15 * 60, TimeValueFlags.Provisional);
	}

	/// <summary>
	/// An out-of-order record earlier than all existing data must rewind IntervalStart to the
	/// earlier record's interval and forward-fill the intermediate intervals with its value; since
	/// value 1 is in range, each full hour accrues the full 3600 seconds. Record times sit a few
	/// minutes into each hour, off the interval boundary, so the carry-forward into the next
	/// interval is exercised.
	/// </summary>
	[TestMethod]
	public void UpdatePastIntervalsWhenOutOfOrderEarlierTime()
	{
		// Arrange
		using var f = new SeriesFixture(destConfig: SeriesFixture.DefaultHourlyDestConfig());
		using var aggregator = new DurationAggregator(f.Source, f.Dest) { ValueRanges = [(1, 1)] };
		aggregator.Initialize();

		f.AddSourceRecord("10:15", 1);
		// Just some pre-act assertions to verify the test setup
		Assert.AreEqual(f.At("10:00"), aggregator.IntervalStart);
		f.AssertDestAt("10:00", 0, TimeValueFlags.Provisional);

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
		// Provisional flag (adding an earlier record must not finish it).
		f.AssertDestAt("10:00", 15 * 60, TimeValueFlags.Provisional);
	}

	/// <summary>
	/// Like <see cref="UpdatePastIntervalsWhenOutOfOrderEarlierTime"/>, but the recomputed last
	/// interval holds two in-window records. This exercises the per-record carry-forward loop in
	/// UpdateFollowingIntervals: the carried-forward value must fill only the gap before the first
	/// record, not be re-added for every record (the span between consecutive records is already
	/// covered by their own values).
	/// </summary>
	[TestMethod]
	public void UpdatePastIntervalsWhenOutOfOrderEarlierTimeWithMultipleRecordsInLastInterval()
	{
		// Arrange
		using var f = new SeriesFixture(destConfig: SeriesFixture.DefaultHourlyDestConfig());
		using var aggregator = new DurationAggregator(f.Source, f.Dest) { ValueRanges = [(1, 1)] };
		aggregator.Initialize();

		f.AddSourceRecord("10:15", 1);
		f.AddSourceRecord("10:30", 5);
		// Just some pre-act assertions to verify the test setup: 10:15 (value=1, in range) covers
		// 10:15 to 10:30 = 15 minutes; 10:30 (value=5) is the last source record so it carries no
		// weight yet.
		Assert.AreEqual(f.At("10:00"), aggregator.IntervalStart);
		f.AssertDestAt("10:00", 15 * 60, TimeValueFlags.Provisional);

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
		// record keeps the interval Provisional.
		f.AssertDestAt("10:00", 30 * 60, TimeValueFlags.Provisional);
	}

	/// <summary>
	/// Checks that identical value ranges are considered equal.
	/// </summary>
	[TestMethod]
	public void ConsiderValueRangesEqualWhenIdentical()
	{
		using var f = new SeriesFixture(destConfig: SeriesFixture.DefaultHourlyDestConfig());
		using var aggregator = new DurationAggregator(f.Source, f.Dest) { ValueRanges = [(1, 1)] };

		Assert.IsTrue(aggregator.AreValueRangesEqual([(1, 1)]));
	}

	/// <summary>
	/// NormalizeValueRanges sorts by Min before comparing, so the same ranges in a different order
	/// are considered equal.
	/// </summary>
	[TestMethod]
	public void ConsiderValueRangesEqualRegardlessOfOrder()
	{
		using var f = new SeriesFixture(destConfig: SeriesFixture.DefaultHourlyDestConfig());
		using var aggregator = new DurationAggregator(f.Source, f.Dest) { ValueRanges = [(5, 7), (1, 3)] };

		Assert.IsTrue(aggregator.AreValueRangesEqual([(1, 3), (5, 7)]));
	}

	/// <summary>
	/// NormalizeValueRanges merges overlapping ranges, so two overlapping ranges normalize to the
	/// single covering range they are compared against. This works in both directions (both
	/// operands are normalized).
	/// </summary>
	[TestMethod]
	public void ConsiderOverlappingValueRangesEqualToTheirMergedForm()
	{
		using var f = new SeriesFixture(destConfig: SeriesFixture.DefaultHourlyDestConfig());
		using var aggregator = new DurationAggregator(f.Source, f.Dest) { ValueRanges = [(1, 5), (3, 8)] };

		Assert.IsTrue(aggregator.AreValueRangesEqual([(1, 8)]));

		using var aggregator2 = new DurationAggregator(f.Source, f.Dest) { ValueRanges = [(1, 8)] };
		Assert.IsTrue(aggregator2.AreValueRangesEqual([(1, 5), (3, 8)]));
	}

	/// <summary>
	/// Touching ranges (the next Min equals the previous Max) are merged, because the non-overlap
	/// condition is strictly greater-than.
	/// </summary>
	[TestMethod]
	public void ConsiderAdjacentValueRangesEqualToTheirMergedForm()
	{
		using var f = new SeriesFixture(destConfig: SeriesFixture.DefaultHourlyDestConfig());
		using var aggregator = new DurationAggregator(f.Source, f.Dest) { ValueRanges = [(1, 5), (5, 10)] };

		Assert.IsTrue(aggregator.AreValueRangesEqual([(1, 10)]));
	}

	/// <summary>
	/// Checks that a range nested in another one is merged into it, so both together equal the
	/// enclosing range.
	/// </summary>
	[TestMethod]
	public void ConsiderNestedValueRangeEqualToEnclosingRange()
	{
		using var f = new SeriesFixture(destConfig: SeriesFixture.DefaultHourlyDestConfig());
		using var aggregator = new DurationAggregator(f.Source, f.Dest) { ValueRanges = [(1, 10), (2, 5)] };

		Assert.IsTrue(aggregator.AreValueRangesEqual([(1, 10)]));
	}

	/// <summary>
	/// Checks that value ranges with a different boundary are considered unequal.
	/// </summary>
	[TestMethod]
	public void ConsiderValueRangesUnequalWhenBoundariesDiffer()
	{
		using var f = new SeriesFixture(destConfig: SeriesFixture.DefaultHourlyDestConfig());
		using var aggregator = new DurationAggregator(f.Source, f.Dest) { ValueRanges = [(1, 5)] };

		Assert.IsFalse(aggregator.AreValueRangesEqual([(1, 6)]));
	}

	/// <summary>
	/// A gap between ranges (the next Min strictly greater than the previous Max) keeps them
	/// separate, so they do not merge into the single covering range.
	/// </summary>
	[TestMethod]
	public void ConsiderValueRangesUnequalWhenSeparatedByGap()
	{
		using var f = new SeriesFixture(destConfig: SeriesFixture.DefaultHourlyDestConfig());
		using var aggregator = new DurationAggregator(f.Source, f.Dest) { ValueRanges = [(1, 5), (6, 10)] };

		Assert.IsFalse(aggregator.AreValueRangesEqual([(1, 10)]));
	}

	/// <summary>
	/// Checks that value ranges with an additional separate range are considered unequal.
	/// </summary>
	[TestMethod]
	public void ConsiderValueRangesUnequalWhenCountDiffers()
	{
		using var f = new SeriesFixture(destConfig: SeriesFixture.DefaultHourlyDestConfig());
		using var aggregator = new DurationAggregator(f.Source, f.Dest) { ValueRanges = [(1, 5), (7, 10)] };

		Assert.IsFalse(aggregator.AreValueRangesEqual([(1, 5)]));
	}

	/// <summary>
	/// Checks that deleting the first source record removes its interval's result, as no earlier
	/// value is left to carry forward into it.
	/// </summary>
	[TestMethod]
	public void DeleteResultWhenNothingIsLeftToCarryForward()
	{
		using var f = new SeriesFixture(destConfig: SeriesFixture.DefaultHourlyDestConfig());
		using var aggregator = new DurationAggregator(f.Source, f.Dest) { ValueRanges = [(1, 1)] };
		aggregator.Initialize();
		f.AddSourceRecord("6:15", 1);
		f.AddSourceRecord("7:15", 5);
		f.AddSourceRecord("9:15", 1);
		f.AddSourceRecord("10:15", 5);

		f.Source.AddOrUpdate(TimeValue.EmptyFor(f.At("6:15")));

		f.AssertDestEmptyAt("6:00");
		// The in-range value before 7:15 is gone
		f.AssertDestAt("7:00", 0);
	}

	/// <summary>
	/// Checks that deleting a source record carries the previous record's value forward over the
	/// time the deleted record covered.
	/// </summary>
	[TestMethod]
	public void CarryRemainingRecordForwardAfterDelete()
	{
		using var f = new SeriesFixture(destConfig: SeriesFixture.DefaultHourlyDestConfig());
		using var aggregator = new DurationAggregator(f.Source, f.Dest) { ValueRanges = [(1, 1)] };
		aggregator.Initialize();
		f.AddSourceRecord("6:15", 1);
		f.AddSourceRecord("7:15", 5);
		f.AddSourceRecord("9:15", 1);
		f.AddSourceRecord("10:15", 5);

		f.Source.AddOrUpdate(TimeValue.EmptyFor(f.At("7:15")));

		f.AssertDestAt("7:00", 60 * 60);
		f.AssertDestAt("8:00", 60 * 60);
		f.AssertDestAt("9:00", 60 * 60);
	}

	/// <summary>
	/// Checks that a late correction of the previous interval's last record to Missing marks the
	/// following interval Missing when it has no valid value of its own.
	/// </summary>
	[TestMethod]
	public void MarkFollowingIntervalMissingOnLateCorrection()
	{
		using var f = new SeriesFixture(destConfig: SeriesFixture.DefaultHourlyDestConfig());
		using var aggregator = new DurationAggregator(f.Source, f.Dest) { ValueRanges = [(1, 1)] };
		aggregator.Initialize();
		f.AddSourceRecord("6:15", 1);
		f.AddSourceRecord("7:15", 0, TimeValueFlags.Missing);
		f.AddSourceRecord("8:15", 1);
		f.AssertDestAt("7:00", 15 * 60, TimeValueFlags.Incomplete);

		f.AddSourceRecord("6:15", 0, TimeValueFlags.Missing);

		f.AssertDestMissingAt("7:00");
	}
}
