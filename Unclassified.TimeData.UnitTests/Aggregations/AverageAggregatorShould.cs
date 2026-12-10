using Unclassified.TimeData.Aggregations;
using Unclassified.TimeData.Storage;
using static Unclassified.TimeData.UnitTests.TestSupport.TestHelper;

namespace Unclassified.TimeData.UnitTests.Aggregations;

/// <summary>
/// Tests for behavior specific to <see cref="AverageAggregator"/>.
/// </summary>
[TestClass]
public class AverageAggregatorShould
{
	// TODO: Add a test that aggregates with and without an intermediate level and compare the end result values

	/// <summary>
	/// Checks that unrated values give each interval its time-weighted average with min and max,
	/// Provisional until the interval is finished.
	/// </summary>
	[TestMethod]
	public void AggregateUnratedValues()
	{
		using var f = new SeriesFixture(
			destConfig: SeriesFixture.DefaultHourlyDestConfigWithMinMax());
		using var aggregator = new AverageAggregator(f.Source, f.Dest);
		aggregator.Initialize();
		f.CaptureDestEvents();

		f.Step(1, "6:00", 20, _ =>
		{
			Assert.AreEqual(f.At("6:00"), aggregator.IntervalStart);
			f.AssertDestAtWithMinMax("6:00", 20, 20, 20, TimeValueFlags.Provisional);
			// Test aggregator's RecordAdded event
			Assert.AreEqual(f.Dest, f.LastEventSender);
			AssertRecordWithMinMaxNoTime(new TimeValue(20, 20, 20, TimeValueFlags.Provisional), f.LastAddedRecord);
		});
		f.Step(2, "6:30", 10, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 20, 10, 20, TimeValueFlags.Provisional);
			// Test aggregator's RecordAdded event
			AssertRecordWithMinMaxNoTime(new TimeValue(20, 10, 20, TimeValueFlags.Provisional), f.LastAddedRecord);
		});
		f.Step(3, "7:00", 40, _ =>
		{
			Assert.AreEqual(f.At("7:00"), aggregator.IntervalStart);
			f.AssertDestAtWithMinMax("6:00", 15, 10, 20);
			f.AssertDestAtWithMinMax("7:00", 40, 40, 40, TimeValueFlags.Provisional);
		});
		f.Step(4, "7:30", 30, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 15, 10, 20);   // Unchanged
			f.AssertDestAtWithMinMax("7:00", 40, 30, 40, TimeValueFlags.Provisional);
		});
		f.Step(5, "8:00", 50, _ =>
		{
			Assert.AreEqual(f.At("8:00"), aggregator.IntervalStart);
			f.AssertDestAtWithMinMax("7:00", 35, 30, 40);
			f.AssertDestAtWithMinMax("8:00", 50, 50, 50, TimeValueFlags.Provisional);
		});

		f.AssertAllStepsPassed();
	}

	/// <summary>
	/// Same scenario as <see cref="AggregateUnratedValues"/>, but the source carries a deviating
	/// min/max range (±5) around each main value. The time-weighted average Value reads only the
	/// main Value, so the value column is identical; the destination min/max columns instead come
	/// from the source's MinValue/MaxValue range and reach 5 wider on each side.
	/// </summary>
	[TestMethod]
	public void AggregateSourceWithMinMaxValues()
	{
		using var f = new SeriesFixture(
			SeriesFixture.DefaultHourlySourceConfigWithMinMax(),
			SeriesFixture.DefaultHourlyDestConfigWithMinMax());
		using var aggregator = new AverageAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:00", 20, 15, 25, _ =>
		{
			Assert.AreEqual(f.At("6:00"), aggregator.IntervalStart);
			f.AssertDestAtWithMinMax("6:00", 20, 15, 25, TimeValueFlags.Provisional);
		});
		f.Step(2, "6:30", 10, 5, 15, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 20, 5, 25, TimeValueFlags.Provisional);
		});
		f.Step(3, "7:00", 40, 35, 45, _ =>
		{
			Assert.AreEqual(f.At("7:00"), aggregator.IntervalStart);
			f.AssertDestAtWithMinMax("6:00", 15, 5, 25);
			f.AssertDestAtWithMinMax("7:00", 40, 35, 45, TimeValueFlags.Provisional);
		});
		f.Step(4, "7:30", 30, 25, 35, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 15, 5, 25);   // Unchanged
			f.AssertDestAtWithMinMax("7:00", 40, 25, 45, TimeValueFlags.Provisional);
		});
		f.Step(5, "8:00", 50, 45, 55, _ =>
		{
			Assert.AreEqual(f.At("8:00"), aggregator.IntervalStart);
			f.AssertDestAtWithMinMax("7:00", 35, 25, 45);
			f.AssertDestAtWithMinMax("8:00", 50, 45, 55, TimeValueFlags.Provisional);
		});

		f.AssertAllStepsPassed();
	}

	/// <summary>
	/// Constant value 10 keeps the average trivial so the test is purely about rating propagation.
	/// </summary>
	[TestMethod]
	public void AggregateRatedValues()
	{
		using var f = new SeriesFixture(
			destConfig: SeriesFixture.DefaultHourlyDestConfigWithMinMax());
		using var aggregator = new AverageAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:00", 10, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10, TimeValueFlags.Provisional);
		});
		f.Step(2, "6:15", 10, TimeValueFlags.Good, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10, TimeValueFlags.Good | TimeValueFlags.Provisional);
		});
		f.Step(3, "6:30", 10, TimeValueFlags.Error, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10, TimeValueFlags.Error | TimeValueFlags.Provisional);
		});
		f.Step(4, "6:45", 10, TimeValueFlags.Warning, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10, TimeValueFlags.Error | TimeValueFlags.Provisional);
		});
		f.Step(5, "7:15", 10, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10, TimeValueFlags.Error);
			f.AssertDestAtWithMinMax("7:00", 10, 10, 10, TimeValueFlags.Warning | TimeValueFlags.Provisional);
		});
		f.Step(6, "8:00", 10, _ =>
		{
			f.AssertDestAtWithMinMax("7:00", 10, 10, 10, TimeValueFlags.Warning);
			f.AssertDestAtWithMinMax("8:00", 10, 10, 10, TimeValueFlags.Provisional);
		});

		f.AssertAllStepsPassed();
	}

	/// <summary>
	/// Checks that the Implausible and Incomplete flags of source records are combined into the
	/// interval result and kept once the interval is finished.
	/// </summary>
	[TestMethod]
	public void AggregateValuesWithOtherFlags()
	{
		using var f = new SeriesFixture(
			destConfig: SeriesFixture.DefaultHourlyDestConfigWithMinMax());
		using var aggregator = new AverageAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:00", 10, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10, TimeValueFlags.Provisional);
		});
		f.Step(2, "6:15", 10, TimeValueFlags.Implausible, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10, TimeValueFlags.Implausible | TimeValueFlags.Provisional);
		});
		f.Step(3, "6:30", 10, TimeValueFlags.Incomplete, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10, TimeValueFlags.Implausible | TimeValueFlags.Incomplete | TimeValueFlags.Provisional);
		});
		f.Step(4, "7:00", 10, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10, TimeValueFlags.Implausible | TimeValueFlags.Incomplete);
			f.AssertDestAtWithMinMax("7:00", 10, 10, 10, TimeValueFlags.Provisional);
		});

		f.AssertAllStepsPassed();
	}

	/// <summary>
	/// Checks that a missing record within an interval is left out of the value but marks the
	/// interval Incomplete.
	/// </summary>
	[TestMethod]
	public void AggregateWithMissingRecordInInterval()
	{
		using var f = new SeriesFixture(
			destConfig: SeriesFixture.DefaultHourlyDestConfigWithMinMax());
		using var aggregator = new AverageAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:00", 10, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10, TimeValueFlags.Provisional);
		});
		// Values of Missing records are ignored completely, but they mark the interval Incomplete
		f.Step(2, "6:30", 999, TimeValueFlags.Missing, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10, TimeValueFlags.Incomplete | TimeValueFlags.Provisional);
		});
		f.Step(3, "6:45", 10, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10, TimeValueFlags.Incomplete | TimeValueFlags.Provisional);
		});
		f.Step(4, "7:00", 10, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10, TimeValueFlags.Incomplete);
		});

		f.AssertAllStepsPassed();
	}

	/// <summary>
	/// Checks that an interval with only missing records is marked Missing.
	/// </summary>
	[TestMethod]
	public void MarkIntervalMissingWhenAllRecordsMissing()
	{
		using var f = new SeriesFixture(
			destConfig: SeriesFixture.DefaultHourlyDestConfigWithMinMax());
		using var aggregator = new AverageAggregator(f.Source, f.Dest);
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
			f.AssertDestAtWithMinMax("7:00", 10, 10, 10, TimeValueFlags.Provisional);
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
		using var f = new SeriesFixture(
			destConfig: SeriesFixture.DefaultHourlyDestConfigWithMinMax());
		using var aggregator = new AverageAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:00", 10, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10, TimeValueFlags.Provisional);
		});
		f.Step(2, "6:30", 0, TimeValueFlags.Missing, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10, TimeValueFlags.Incomplete | TimeValueFlags.Provisional);
		});
		f.Step(3, "9:00", 20, _ =>
		{
			Assert.AreEqual(f.At("9:00"), aggregator.IntervalStart);
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10, TimeValueFlags.Incomplete);
			// The last record before the empty intervals is missing, so the missing mark is carried
			// forward into them.
			f.AssertDestMissingAt("7:00");
			f.AssertDestMissingAt("8:00");
			f.AssertDestAtWithMinMax("9:00", 20, 20, 20, TimeValueFlags.Provisional);
		});

		f.AssertAllStepsPassed();
	}

	/// <summary>
	/// Records sit a few minutes into each interval so the previous interval's last value carries
	/// into the next one (a record exactly at the interval start would suppress that).
	/// </summary>
	[TestMethod]
	public void CarryForwardFromPreviousInterval()
	{
		using var f = new SeriesFixture(
			destConfig: SeriesFixture.DefaultHourlyDestConfigWithMinMax());
		using var aggregator = new AverageAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:15", 10, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10, TimeValueFlags.Provisional);
		});
		f.Step(2, "7:30", 20, _ =>
		{
			Assert.AreEqual(f.At("7:00"), aggregator.IntervalStart);
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10);
			// 7:00 holds the carried-forward 10 until 7:30; the just-added 20 has no weight yet.
			f.AssertDestAtWithMinMax("7:00", 10, 10, 20, TimeValueFlags.Provisional);
		});
		f.Step(3, "8:30", 30, _ =>
		{
			Assert.AreEqual(f.At("8:00"), aggregator.IntervalStart);
			f.AssertDestAtWithMinMax("7:00", 15, 10, 20);
			f.AssertDestAtWithMinMax("8:00", 20, 20, 30, TimeValueFlags.Provisional);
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
		using var f = new SeriesFixture(
			destConfig: SeriesFixture.DefaultHourlyDestConfigWithMinMax());
		using var aggregator = new AverageAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:15", 10, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10, TimeValueFlags.Provisional);
		});
		f.Step(2, "9:30", 20, _ =>
		{
			Assert.AreEqual(f.At("9:00"), aggregator.IntervalStart);
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10);
			f.AssertDestAtWithMinMax("7:00", 10, 10, 10);
			f.AssertDestAtWithMinMax("8:00", 10, 10, 10);
			f.AssertDestAtWithMinMax("9:00", 10, 10, 20, TimeValueFlags.Provisional);
		});

		f.AssertAllStepsPassed();
	}

	/// <summary>
	/// Checks that the rating of a carried-forward record is kept in the intervals it is carried
	/// into.
	/// </summary>
	[TestMethod]
	public void CarryForwardPreservesRatingsAndFlags()
	{
		using var f = new SeriesFixture(
			destConfig: SeriesFixture.DefaultHourlyDestConfigWithMinMax());
		using var aggregator = new AverageAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:15", 10, TimeValueFlags.Warning, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10, TimeValueFlags.Warning | TimeValueFlags.Provisional);
		});
		f.Step(2, "8:30", 20, _ =>
		{
			// The carried-forward Warning record propagates its rating into the filled and the
			// following interval.
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10, TimeValueFlags.Warning);
			f.AssertDestAtWithMinMax("7:00", 10, 10, 10, TimeValueFlags.Warning);
			f.AssertDestAtWithMinMax("8:00", 10, 10, 20, TimeValueFlags.Warning | TimeValueFlags.Provisional);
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
		using var f = new SeriesFixture(
			destConfig: SeriesFixture.DefaultHourlyDestConfigWithMinMax());
		using var aggregator = new AverageAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:00", 10, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10, TimeValueFlags.Provisional);
		});
		f.Step(2, "6:40", 40, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 10, 10, 40, TimeValueFlags.Provisional);
		});
		// 6:20 arrives after 6:40 (out of order) but within the same interval: the interval
		// restarts and recomputes from all three source records.
		f.Step(3, "6:20", 20, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 15, 10, 40, TimeValueFlags.Provisional);
		});
		// Replace existing value, update result
		f.Step(4, "6:00", 80, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 50, 20, 80, TimeValueFlags.Provisional);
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
		using var f = new SeriesFixture(
			destConfig: SeriesFixture.DefaultHourlyDestConfigWithMinMax());
		using var aggregator = new AverageAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:15", 10, _ =>
		{
			Assert.AreEqual(f.At("6:00"), aggregator.IntervalStart);
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10, TimeValueFlags.Provisional);
		});
		aggregator.FinishInterval(f.At("7:00"));
		f.StepNoAdd(2, _ =>
		{
			Assert.AreEqual(f.At("7:00"), aggregator.IntervalStart);
			// 6:00 is now finished (Provisional cleared)
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10);
			f.AssertDestEmptyAt("7:00");
		});

		f.AssertAllStepsPassed();
	}

	/// <summary>
	/// Checks that the previous interval's value is not carried into an interval whose first record
	/// lies exactly at its start.
	/// </summary>
	[TestMethod]
	public void SuppressCarryForwardForRecordAtIntervalStart()
	{
		using var f = new SeriesFixture(
			destConfig: SeriesFixture.DefaultHourlyDestConfigWithMinMax());
		using var aggregator = new AverageAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:15", 10, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10, TimeValueFlags.Provisional);
		});
		// 7:00 lands exactly on the interval start, so the previous interval's value is NOT carried
		// forward: 7:00 starts fresh at 20, not the carried 10.
		f.Step(2, "7:00", 20, _ =>
		{
			Assert.AreEqual(f.At("7:00"), aggregator.IntervalStart);
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10);
			f.AssertDestAtWithMinMax("7:00", 20, 20, 20, TimeValueFlags.Provisional);
		});

		f.AssertAllStepsPassed();
	}

	/// <summary>
	/// FinishInterval advances the interval but writes no record (a carry-forward value alone must
	/// not produce one). When that interval's own first record then arrives exactly at the interval
	/// start, it supersedes the carry-forward completely: the interval restarts from scratch, so
	/// value and min/max reflect only the new record.
	/// </summary>
	[TestMethod]
	public void ResetIntervalWhenRecordArrivesAtIntervalStartAfterFinishInterval()
	{
		using var f = new SeriesFixture(
			destConfig: SeriesFixture.DefaultHourlyDestConfigWithMinMax());
		using var aggregator = new AverageAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:15", 10, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10, TimeValueFlags.Provisional);
		});
		aggregator.FinishInterval(f.At("7:00"));
		f.StepNoAdd(2, _ =>
		{
			Assert.AreEqual(f.At("7:00"), aggregator.IntervalStart);
			f.AssertDestEmptyAt("7:00");
		});
		f.Step(3, "7:00", 20, _ =>
		{
			f.AssertDestAtWithMinMax("7:00", 20, 20, 20, TimeValueFlags.Provisional);
		});

		f.AssertAllStepsPassed();
	}

	/// <summary>
	/// Like <see cref="ResetIntervalWhenRecordArrivesAtIntervalStartAfterFinishInterval"/>, but the
	/// carried-forward value is Missing. The record arriving at the interval start supersedes the
	/// missing carry-forward, so the interval is a clean value and is not marked Missing.
	/// </summary>
	[TestMethod]
	public void ResetMissingCarryForwardWhenRecordArrivesAtIntervalStartAfterFinishInterval()
	{
		using var f = new SeriesFixture(
			destConfig: SeriesFixture.DefaultHourlyDestConfigWithMinMax());
		using var aggregator = new AverageAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:30", 0, TimeValueFlags.Missing, _ =>
		{
			f.AssertDestMissingAt("6:00");
		});
		aggregator.FinishInterval(f.At("7:00"));
		f.StepNoAdd(2, _ =>
		{
			Assert.AreEqual(f.At("7:00"), aggregator.IntervalStart);
			f.AssertDestEmptyAt("7:00");
		});
		f.Step(3, "7:00", 20, _ =>
		{
			f.AssertDestAtWithMinMax("7:00", 20, 20, 20, TimeValueFlags.Provisional);
		});

		f.AssertAllStepsPassed();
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
		// The higher-level aggregator under test
		using var f = new SeriesFixture(
			destConfig: SeriesFixture.DefaultHourlyDestConfigWithMinMax());
		using var g = new SeriesFixture();   // a stand-in raw-source aggregator, only its LastSourceRecordTime matters
		using var rawAggregator = new AverageAggregator(g.Source, g.Dest) { IsRawSourceAggregator = true };
		using var aggregator = new AverageAggregator(f.Source, f.Dest);
		rawAggregator.Initialize();
		aggregator.Initialize();
		aggregator.RawSourceAggregator = rawAggregator;

		f.Step(1, "6:15", 10, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10, TimeValueFlags.Provisional);
		});
		// The raw source has meanwhile advanced to 7:30, past the 7:00 interval start and beyond
		// the higher-level aggregator's own last source record (6:15).
		g.AddSourceRecord("7:30", 99);
		aggregator.FinishInterval(f.At("7:00"));
		f.StepNoAdd(2, _ =>
		{
			Assert.AreEqual(f.At("7:00"), aggregator.IntervalStart);
			// Unlike the plain carry-forward case (which would stay empty), the connected raw
			// source extends coverage into 7:00, so a provisional value (the carried 10) is written.
			f.AssertDestAtWithMinMax("7:00", 10, 10, 10, TimeValueFlags.Provisional);
		});

		f.AssertAllStepsPassed();
	}

	/// <summary>
	/// A record older than the destination's length window is ignored: after establishing state
	/// with one in-window record, adding a record from before the window leaves everything
	/// unchanged.
	/// </summary>
	[TestMethod]
	public void IgnoreRecordOlderThanLength()
	{
		using var f = new SeriesFixture(
			destConfig: SeriesFixture.DefaultHourlyDestConfigWithMinMax());
		using var aggregator = new AverageAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "10:15", 5, _ =>
		{
			Assert.AreEqual(f.At("10:00"), aggregator.IntervalStart);
			f.AssertDestAtWithMinMax("10:00", 5, 5, 5, TimeValueFlags.Provisional);
		});
		f.Step(2, "-2.04:00", 99, _ =>
		{
			Assert.AreEqual(f.At("10:00"), aggregator.IntervalStart);
			f.AssertDestAtWithMinMax("10:00", 5, 5, 5, TimeValueFlags.Provisional);
		});

		f.AssertAllStepsPassed();
	}

	/// <summary>
	/// An out-of-order record earlier than all existing data must rewind IntervalStart to the
	/// earlier record's interval and forward-fill the intermediate intervals with its value
	/// (Average fills empty intervals from the prior last value). Record times sit a few minutes
	/// into each hour, off the interval boundary, so the carry-forward into the next interval is
	/// exercised.
	/// </summary>
	[TestMethod]
	public void UpdatePastIntervalsWhenOutOfOrderEarlierTime()
	{
		// Arrange
		using var f = new SeriesFixture(
			destConfig: SeriesFixture.DefaultHourlyDestConfigWithMinMax());
		using var aggregator = new AverageAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.AddSourceRecord("10:15", 5);
		// Just some pre-act assertions to verify the test setup
		Assert.AreEqual(f.At("10:00"), aggregator.IntervalStart);
		f.AssertDestAtWithMinMax("10:00", 5, 5, 5, TimeValueFlags.Provisional);

		// Act
		f.AddSourceRecord("5:15", 3);

		// Assert
		Assert.AreEqual(f.At("5:00"), aggregator.IntervalStart);
		// 5:00 is finalized (no Provisional) because LastSourceRecordTime stays at 10:15 after
		// the rewind; the aggregator sees a record after this interval, so it treats 5:00 as
		// closed.
		f.AssertDestAtWithMinMax("5:00", 3, 3, 3);
		// 6:00 to 9:00 had no source records and get forward-filled by UpdateFollowingIntervals
		// from the rewind record's value.
		f.AssertDestAtWithMinMax("6:00", 3, 3, 3);
		f.AssertDestAtWithMinMax("7:00", 3, 3, 3);
		f.AssertDestAtWithMinMax("8:00", 3, 3, 3);
		f.AssertDestAtWithMinMax("9:00", 3, 3, 3);
		// 10:00 holds value=3, min=3, max=5, and stays Provisional:
		// - The carry-forward value at the start of 10:00 is 3 (the last value seen, from 5:15).
		// - The new record (10:15, value 5) just arrived, so the time elapsed since it is zero
		//   and it has no weight in the time-weighted average yet. Hence value=3, only the
		//   carry-forward contributes weight so far. The value will settle to the real weighted
		//   average once the next record arrives and gives the 5 a non-zero weight.
		// - min/max consider the carry-forward value 3 from the previous interval as well as
		//   the in-interval value 5, so min = 3 and max = 5.
		// - 10:15 is still the last source record, so nothing closes the interval yet: it remains
		//   Provisional, just as it was before the earlier record was inserted. Adding a value for
		//   an earlier interval must not clear an unfinished interval's Provisional flag.
		f.AssertDestAtWithMinMax("10:00", 3, 3, 5, TimeValueFlags.Provisional);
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
		using var f = new SeriesFixture(
			destConfig: SeriesFixture.DefaultHourlyDestConfigWithMinMax());
		using var aggregator = new AverageAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.AddSourceRecord("10:15", 5);
		f.AddSourceRecord("10:30", 7);
		// Just some pre-act assertions to verify the test setup: 10:15 (value=5) covers 10:15 to
		// 10:30 with weight, so the time-weighted value is 5; 10:30 (value=7) is the last source
		// record so it has no weight yet, but it still widens max to 7.
		Assert.AreEqual(f.At("10:00"), aggregator.IntervalStart);
		f.AssertDestAtWithMinMax("10:00", 5, 5, 7, TimeValueFlags.Provisional);

		// Act
		f.AddSourceRecord("5:15", 3);

		// Assert
		Assert.AreEqual(f.At("5:00"), aggregator.IntervalStart);
		// 5:00 to 9:00 behave exactly as in the single-record test: the carry-forward value=3 from
		// 5:15 finalizes 5:00 and forward-fills the empty 6:00 to 9:00 intervals.
		f.AssertDestAtWithMinMax("5:00", 3, 3, 3);
		f.AssertDestAtWithMinMax("6:00", 3, 3, 3);
		f.AssertDestAtWithMinMax("7:00", 3, 3, 3);
		f.AssertDestAtWithMinMax("8:00", 3, 3, 3);
		f.AssertDestAtWithMinMax("9:00", 3, 3, 3);
		// 10:00 is recomputed by the rewind and now contains two in-window records:
		// - the carry-forward value=3 covers 10:00 to 10:15 (weight 900s, sum 2700),
		// - 10:15 (value=5) covers 10:15 to 10:30 (weight 900s, sum 4500),
		// - 10:30 (value=7) is the last source record so its own time carries no weight yet.
		// Time-weighted value = (2700 + 4500) / 1800 = 4. The carry value=3 must NOT also be
		// counted over the 10:15 to 10:30 span (that would drag the value down to 3.5). min=3
		// (carry), max=7 (10:30). 10:30 still being the last record keeps the interval Provisional.
		f.AssertDestAtWithMinMax("10:00", 4, 3, 7, TimeValueFlags.Provisional);
	}

	/// <summary>
	/// A buffered source batch that rewrites an early record and deletes the later ones delivers
	/// the rewritten record first, while the source storage already lacks everything after it. The
	/// forward fill of the following intervals must stop at the end of the source data instead of
	/// trusting LastSourceRecordTime, which still names the deleted last record and so promises an
	/// interval with own values that will never be reached.
	/// </summary>
	/// <remarks>
	/// A regression of this walks intervals forever, so the timeout turns the hang into a failure
	/// instead of stalling the whole test run. The endless loop would be in library code that
	/// observes no cancellation token, so only the non-cooperative timeout, which stops waiting for
	/// the test method, can end the test.
	/// </remarks>
	[TestMethod]
#pragma warning disable MSTEST0045   // Cooperative cancellation cannot stop a loop that observes no token
	[Timeout(30000)]
#pragma warning restore MSTEST0045
	public void StopForwardFillWhenSourceEndsBeforeLastSourceRecordTime()
	{
		// Arrange
		using var f = new SeriesFixture(
			destConfig: SeriesFixture.DefaultHourlyDestConfigWithMinMax());
		using var aggregator = new AverageAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.AddSourceRecord("5:15", 3);
		f.AddSourceRecord("10:15", 5);
		// Just some pre-act assertions to verify the test setup
		Assert.AreEqual(f.At("10:00"), aggregator.IntervalStart);
		Assert.AreEqual(f.At("10:15"), aggregator.LastSourceRecordTime);
		f.AssertDestAtWithMinMax("6:00", 3, 3, 3);

		// Act
		// One batch that updates 5:15 and deletes the last record. Both writes reach the storage
		// right away, but the events are replayed in that order afterwards, so the aggregator
		// processes the 5:15 update while the source already ends there and its own
		// LastSourceRecordTime still points at the deleted 10:15.
		f.Source.BufferRecordAddedEvent = true;
		f.AddSourceRecord("5:15", 4);
		f.Source.AddOrUpdate(TimeValue.EmptyFor(f.At("10:15")));
		f.Source.BufferRecordAddedEvent = false;

		// Assert
		// 5:15 is the last source record now, so its interval is finalized with the updated value
		f.AssertDestAtWithMinMax("5:00", 4, 4, 4);
		// Nothing is filled beyond it, and the records the deleted 10:15 had produced are gone
		f.AssertDestEmptyAt("6:00");
		f.AssertDestEmptyAt("9:00");
		f.AssertDestEmptyAt("10:00");
		Assert.AreEqual(f.At("5:15"), aggregator.LastSourceRecordTime);
	}

	/// <summary>
	/// Aggregating a realistic batch of source data must yield correct per-interval results despite
	/// out-of-order, replaced, and out-of-window records.
	/// </summary>
	[TestMethod]
	public void AggregateExistingData()
	{
		using var f = new SeriesFixture(
			destConfig: SeriesFixture.DefaultHourlyDestConfigWithMinMax());
		TimeValue[] records =
		[
			new TimeValue(f.At("6:00"),   1),
			new TimeValue(f.At("6:06"),   2),
			new TimeValue(f.At("7:00"),   3),
			new TimeValue(f.At("7:30"),   4),
			new TimeValue(f.At("8:00"),   5),
			new TimeValue(f.At("8:15"),   6),
			new TimeValue(f.At("8:30"),   7),
			new TimeValue(f.At("8:30"),   8),
			new TimeValue(f.At("8:15"),   9),
			new TimeValue(f.At("8:45"),  10),
			new TimeValue(f.At("9:15"),  11),
			new TimeValue(f.At("9:30"),  12),
			new TimeValue(f.At("13:30"), 13),
			new TimeValue(f.At("14:00"), 14),
			new TimeValue(f.At("10:12"), 15),
			new TimeValue(f.At("15:45"), 16),
			new TimeValue(f.At("-2.04:00"), 17),
			new TimeValue(f.At("2:00"),  18),
		];

		foreach (var record in records)
		{
			f.Source.AddOrUpdate(record);
		}

		using var aggregator = new AverageAggregator(f.Source, f.Dest)
		{
			// Counts the destination length back to the start of the test day
			TimeProvider = new FixedTimeProvider(f.At("1.00:00")),
		};

		aggregator.Initialize();

		f.AssertDestEmptyAt("1:00");
		f.AssertDestAtWithMinMax("2:00", 18, 18, 18);
		f.AssertDestAtWithMinMax("3:00", 18, 18, 18);
		f.AssertDestAtWithMinMax("4:00", 18, 18, 18);
		f.AssertDestAtWithMinMax("5:00", 18, 18, 18);
		f.AssertDestAtWithMinMax("6:00", 1.9, 1, 2);
		f.AssertDestAtWithMinMax("7:00", 3.5, 3, 4);
		f.AssertDestAtWithMinMax("8:00", 8, 5, 10);
		f.AssertDestAtWithMinMax("9:00", 11.25, 10, 12);
		f.AssertDestAtWithMinMax("10:00", 14.4, 12, 15);
		f.AssertDestAtWithMinMax("11:00", 15, 15, 15);
		f.AssertDestAtWithMinMax("12:00", 15, 15, 15);
		f.AssertDestAtWithMinMax("13:00", 14, 13, 15);
		f.AssertDestAtWithMinMax("14:00", 14, 14, 14);
		f.AssertDestAtWithMinMax("15:00", 14, 14, 16, TimeValueFlags.Provisional);
	}

	/// <summary>
	/// Chaining two aggregation levels (source → 1-minute → 5-minute) over a smooth sine source
	/// must produce strictly varying values that change only gradually between adjacent destination
	/// records at each level.
	/// </summary>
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

		using var sourceSeries = new FileFlexibleTimeSeries(tempDir.FullName, "src_", sourceConfig);
		using var dest1Series = new FileFixedTimeSeries(tempDir.FullName, dest1Config.Interval.ToString(), dest1Config);
		using var dest2Series = new FileFixedTimeSeries(tempDir.FullName, dest2Config.Interval.ToString(), dest2Config);

		using var aggregator1 = new AverageAggregator(sourceSeries, dest1Series);
		using var aggregator2 = new AverageAggregator(dest1Series, dest2Series);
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
				Assert.IsLessThan(0.25, Math.Abs(record.Value - prevRecord.Value));
			}
			prevRecord = record;
		}

		prevRecord = TimeValue.Empty;
		foreach (var record in dest2Series.GetRange(DateTime.MinValue, DateTime.MaxValue))
		{
			if (!prevRecord.IsEmpty)
			{
				Assert.AreNotEqual(prevRecord.Value, record.Value);
				Assert.IsLessThan(1.1, Math.Abs(record.Value - prevRecord.Value));
			}
			prevRecord = record;
		}

		// Each finished value follows from its own inputs at the level below
		AssertAggregatedFromInputs(sourceSeries, dest1Series, TimeSpan.FromMinutes(1), r => r.Average(x => x.Value));
		AssertAggregatedFromInputs(dest1Series, dest2Series, TimeSpan.FromMinutes(5), r => r.Average(x => x.Value));
	}

	/// <summary>
	/// Missing source records propagate correctly through two cascaded aggregation levels: the
	/// destination intervals covering the missing span are marked Missing at both levels while the
	/// surrounding intervals are not.
	/// </summary>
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

		using var sourceSeries = new FileFlexibleTimeSeries(tempDir.FullName, "src_", sourceConfig);
		using var dest1Series = new FileFixedTimeSeries(tempDir.FullName, dest1Config.Interval.ToString(), dest1Config);
		using var dest2Series = new FileFixedTimeSeries(tempDir.FullName, dest2Config.Interval.ToString(), dest2Config);

		using var aggregator1 = new AverageAggregator(sourceSeries, dest1Series);
		using var aggregator2 = new AverageAggregator(dest1Series, dest2Series);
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

	/// <summary>
	/// Checks that deleting the first source record removes its interval's result, as no earlier
	/// value is left to carry forward into it.
	/// </summary>
	[TestMethod]
	public void DeleteResultWhenNothingIsLeftToCarryForward()
	{
		using var f = new SeriesFixture();
		using var aggregator = new AverageAggregator(f.Source, f.Dest);
		aggregator.Initialize();
		f.AddSourceRecord("6:15", 10);
		f.AddSourceRecord("7:15", 20);
		f.AddSourceRecord("9:15", 30);
		f.AddSourceRecord("10:15", 40);

		f.Source.AddOrUpdate(TimeValue.EmptyFor(f.At("6:15")));

		f.AssertDestEmptyAt("6:00");
		// Nothing is known before 7:15 any more
		f.AssertDestAt("7:00", 20);
	}

	/// <summary>
	/// Checks that deleting a source record carries the previous record's value forward over the
	/// time the deleted record covered.
	/// </summary>
	[TestMethod]
	public void CarryRemainingRecordForwardAfterDelete()
	{
		using var f = new SeriesFixture();
		using var aggregator = new AverageAggregator(f.Source, f.Dest);
		aggregator.Initialize();
		f.AddSourceRecord("6:15", 10);
		f.AddSourceRecord("7:15", 20);
		f.AddSourceRecord("9:15", 30);
		f.AddSourceRecord("10:15", 40);

		f.Source.AddOrUpdate(TimeValue.EmptyFor(f.At("7:15")));

		f.AssertDestAt("7:00", 10);
		f.AssertDestAt("8:00", 10);
		// 15 minutes of 10, 45 minutes of 30
		f.AssertDestAt("9:00", 25);
	}

	/// <summary>
	/// Checks that a late correction of the previous interval's last record to Missing marks the
	/// following interval Missing when it has no valid value of its own.
	/// </summary>
	[TestMethod]
	public void MarkFollowingIntervalMissingOnLateCorrection()
	{
		using var f = new SeriesFixture();
		using var aggregator = new AverageAggregator(f.Source, f.Dest);
		aggregator.Initialize();
		f.AddSourceRecord("6:15", 10);
		f.AddSourceRecord("7:15", 0, TimeValueFlags.Missing);
		f.AddSourceRecord("8:15", 30);
		f.AssertDestAt("7:00", 10, TimeValueFlags.Incomplete);

		f.AddSourceRecord("6:15", 0, TimeValueFlags.Missing);

		f.AssertDestMissingAt("7:00");
	}

	/// <summary>
	/// Checks that a late correction of the previous interval's last record recomputes the
	/// following interval with the carried rating merged into its own flags.
	/// </summary>
	[TestMethod]
	public void MergeCarriedFlagsOnLateCorrection()
	{
		using var f = new SeriesFixture();
		using var aggregator = new AverageAggregator(f.Source, f.Dest);
		aggregator.Initialize();
		f.AddSourceRecord("6:15", 10, TimeValueFlags.Error);
		f.AddSourceRecord("7:15", 0, TimeValueFlags.Missing);
		f.AddSourceRecord("7:30", 20);
		f.AddSourceRecord("8:10", 30);

		f.AddSourceRecord("6:15", 11, TimeValueFlags.Error);

		// 15 minutes of 11, 15 minutes missing, 30 minutes of 20
		f.AssertDestAt("7:00", 17, TimeValueFlags.Error | TimeValueFlags.Incomplete);
	}

	/// <summary>
	/// Checks that a late correction of a source record's min/max range is carried forward into the
	/// following intervals.
	/// </summary>
	[TestMethod]
	public void CarrySourceRangeOnLateCorrection()
	{
		using var f = new SeriesFixture(
			sourceConfig: SeriesFixture.DefaultHourlySourceConfigWithMinMax(),
			destConfig: SeriesFixture.DefaultHourlyDestConfigWithMinMax());
		using var aggregator = new AverageAggregator(f.Source, f.Dest);
		aggregator.Initialize();
		f.Source.AddOrUpdate(new TimeValue(f.At("6:15"), 10, 5, 15));
		f.AddSourceRecord("9:30", 20);

		f.Source.AddOrUpdate(new TimeValue(f.At("6:15"), 10, 4, 16));

		f.AssertDestAtWithMinMax("7:00", 10, 4, 16);
		f.AssertDestAtWithMinMax("8:00", 10, 4, 16);
	}
}
