using Unclassified.TimeData.Aggregations;
using Unclassified.TimeData.Storage;
using Unclassified.TimeData.UnitTests.Helpers;
using static Unclassified.TimeData.UnitTests.Helpers.TestHelper;

namespace Unclassified.TimeData.UnitTests.Aggregations;

[TestClass]
public class AverageAggregatorShould
{
	// TODO: Add a test that aggregates with and without an intermediate level and compare the end result values

	[TestMethod]
	public void AggregateUnratedValues()
	{
		using var f = new SeriesFixture();
		using var aggregator = new AverageAggregator(f.Source, f.Dest);
		aggregator.Initialize();
		f.CaptureDestEvents();

		f.Step(1, "6:00", 20, _ =>
		{
			Assert.AreEqual(f.At("6:00"), aggregator.IntervalStart);
			f.AssertDestAtWithMinMax("6:00", 20, 20, 20, TimeValueFlags.Incomplete);
			// Test aggregator's RecordAdded event
			Assert.AreEqual(f.Dest, f.LastEventSender);
			AssertRecordWithMinMaxNoTime(new TimeValue(20, 20, 20, TimeValueFlags.Incomplete), f.LastAddedRecord);
		});
		f.Step(2, "6:30", 10, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 20, 10, 20, TimeValueFlags.Incomplete);
			// Test aggregator's RecordAdded event
			AssertRecordWithMinMaxNoTime(new TimeValue(20, 10, 20, TimeValueFlags.Incomplete), f.LastAddedRecord);
		});
		f.Step(3, "7:00", 40, _ =>
		{
			Assert.AreEqual(f.At("7:00"), aggregator.IntervalStart);
			f.AssertDestAtWithMinMax("6:00", 15, 10, 20);
			f.AssertDestAtWithMinMax("7:00", 40, 40, 40, TimeValueFlags.Incomplete);
		});
		f.Step(4, "7:30", 30, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 15, 10, 20);   // Unchanged
			f.AssertDestAtWithMinMax("7:00", 40, 30, 40, TimeValueFlags.Incomplete);
		});
		f.Step(5, "8:00", 50, _ =>
		{
			Assert.AreEqual(f.At("8:00"), aggregator.IntervalStart);
			f.AssertDestAtWithMinMax("7:00", 35, 30, 40);
			f.AssertDestAtWithMinMax("8:00", 50, 50, 50, TimeValueFlags.Incomplete);
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void AggregateSourceWithMinMaxValues()
	{
		// Same scenario as AggregateUnratedValues, but the source carries a deviating min/max range
		// around each main value (MinValue -5 and MaxValue +5). The time-weighted average Value is
		// computed from the main Value only, so the value column is identical to
		// AggregateUnratedValues. The destination min/max columns, however, are taken from the
		// source's MinValue/MaxValue range, so they reach 5 wider on each side than the plain
		// main-value range that AggregateUnratedValues produces.

		using var f = new SeriesFixture(SeriesFixture.DefaultHourlySourceConfigWithMinMax());
		using var aggregator = new AverageAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:00", 20, 15, 25, _ =>
		{
			Assert.AreEqual(f.At("6:00"), aggregator.IntervalStart);
			f.AssertDestAtWithMinMax("6:00", 20, 15, 25, TimeValueFlags.Incomplete);
		});
		f.Step(2, "6:30", 10, 5, 15, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 20, 5, 25, TimeValueFlags.Incomplete);
		});
		f.Step(3, "7:00", 40, 35, 45, _ =>
		{
			Assert.AreEqual(f.At("7:00"), aggregator.IntervalStart);
			f.AssertDestAtWithMinMax("6:00", 15, 5, 25);
			f.AssertDestAtWithMinMax("7:00", 40, 35, 45, TimeValueFlags.Incomplete);
		});
		f.Step(4, "7:30", 30, 25, 35, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 15, 5, 25);   // Unchanged
			f.AssertDestAtWithMinMax("7:00", 40, 25, 45, TimeValueFlags.Incomplete);
		});
		f.Step(5, "8:00", 50, 45, 55, _ =>
		{
			Assert.AreEqual(f.At("8:00"), aggregator.IntervalStart);
			f.AssertDestAtWithMinMax("7:00", 35, 25, 45);
			f.AssertDestAtWithMinMax("8:00", 50, 45, 55, TimeValueFlags.Incomplete);
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void AggregateRatedValues()
	{
		// Constant value 10 keeps the average trivial so the test is purely about the rating

		using var f = new SeriesFixture();
		using var aggregator = new AverageAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:00", 10, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10, TimeValueFlags.Incomplete);
		});
		f.Step(2, "6:15", 10, TimeValueFlags.Good, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10, TimeValueFlags.Good | TimeValueFlags.Incomplete);
		});
		f.Step(3, "6:30", 10, TimeValueFlags.Error, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10, TimeValueFlags.Error | TimeValueFlags.Incomplete);
		});
		f.Step(4, "6:45", 10, TimeValueFlags.Warning, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10, TimeValueFlags.Error | TimeValueFlags.Incomplete);
		});
		f.Step(5, "7:15", 10, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10, TimeValueFlags.Error);
			f.AssertDestAtWithMinMax("7:00", 10, 10, 10, TimeValueFlags.Warning | TimeValueFlags.Incomplete);
		});
		f.Step(6, "8:00", 10, _ =>
		{
			f.AssertDestAtWithMinMax("7:00", 10, 10, 10, TimeValueFlags.Warning);
			f.AssertDestAtWithMinMax("8:00", 10, 10, 10, TimeValueFlags.Incomplete);
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void AggregateValuesWithOtherFlags()
	{
		using var f = new SeriesFixture();
		using var aggregator = new AverageAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:00", 10, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10, TimeValueFlags.Incomplete);
		});
		f.Step(2, "6:15", 10, TimeValueFlags.Implausible, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10, TimeValueFlags.Implausible | TimeValueFlags.Incomplete);
		});
		f.Step(3, "6:30", 10, TimeValueFlags.Incomplete, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10, TimeValueFlags.Implausible | TimeValueFlags.Incomplete);
		});
		f.Step(4, "7:00", 10, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10, TimeValueFlags.Implausible | TimeValueFlags.Incomplete);
			f.AssertDestAtWithMinMax("7:00", 10, 10, 10, TimeValueFlags.Incomplete);
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void AggregateWithMissingRecordInInterval()
	{
		using var f = new SeriesFixture();
		using var aggregator = new AverageAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:00", 10, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10, TimeValueFlags.Incomplete);
		});
		// Values of Missing records are ignored completely
		f.Step(2, "6:30", 999, TimeValueFlags.Missing, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10, TimeValueFlags.Incomplete);
		});
		f.Step(3, "6:45", 10, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10, TimeValueFlags.Incomplete);
		});
		f.Step(4, "7:00", 10, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10, TimeValueFlags.Incomplete);
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void MarkIntervalMissingWhenAllRecordsMissing()
	{
		using var f = new SeriesFixture();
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
			f.AssertDestAtWithMinMax("7:00", 10, 10, 10, TimeValueFlags.Incomplete);
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void CarryMissingForwardToFollowingIntervals()
	{
		using var f = new SeriesFixture();
		using var aggregator = new AverageAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:00", 10, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10, TimeValueFlags.Incomplete);
		});
		f.Step(2, "6:30", 0, TimeValueFlags.Missing, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10, TimeValueFlags.Incomplete);
		});
		f.Step(3, "9:00", 20, _ =>
		{
			Assert.AreEqual(f.At("9:00"), aggregator.IntervalStart);
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10, TimeValueFlags.Incomplete);
			// The last record before the empty intervals is missing, so the missing mark is carried
			// forward into them.
			f.AssertDestMissingAt("7:00");
			f.AssertDestMissingAt("8:00");
			f.AssertDestAtWithMinMax("9:00", 20, 20, 20, TimeValueFlags.Incomplete);
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void CarryForwardFromPreviousInterval()
	{
		// Records sit a few minutes into the interval so the previous interval's last value carries
		// into the next interval (a record exactly at the interval start would suppress that).

		using var f = new SeriesFixture();
		using var aggregator = new AverageAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:15", 10, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10, TimeValueFlags.Incomplete);
		});
		f.Step(2, "7:30", 20, _ =>
		{
			Assert.AreEqual(f.At("7:00"), aggregator.IntervalStart);
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10);
			// 7:00 holds the carried-forward 10 until 7:30; the just-added 20 has no weight yet.
			f.AssertDestAtWithMinMax("7:00", 10, 10, 20, TimeValueFlags.Incomplete);
		});
		f.Step(3, "8:30", 30, _ =>
		{
			Assert.AreEqual(f.At("8:00"), aggregator.IntervalStart);
			f.AssertDestAtWithMinMax("7:00", 15, 10, 20);
			f.AssertDestAtWithMinMax("8:00", 20, 20, 30, TimeValueFlags.Incomplete);
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void CarryForwardAcrossSkippedIntervals()
	{
		using var f = new SeriesFixture();
		using var aggregator = new AverageAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:15", 10, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10, TimeValueFlags.Incomplete);
		});
		f.Step(2, "9:30", 20, _ =>
		{
			Assert.AreEqual(f.At("9:00"), aggregator.IntervalStart);
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10);
			f.AssertDestAtWithMinMax("7:00", 10, 10, 10);
			f.AssertDestAtWithMinMax("8:00", 10, 10, 10);
			f.AssertDestAtWithMinMax("9:00", 10, 10, 20, TimeValueFlags.Incomplete);
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void CarryForwardPreservesRatingsAndFlags()
	{
		using var f = new SeriesFixture();
		using var aggregator = new AverageAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:15", 10, TimeValueFlags.Warning, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10, TimeValueFlags.Warning | TimeValueFlags.Incomplete);
		});
		f.Step(2, "8:30", 20, _ =>
		{
			// The carried-forward Warning record propagates its rating into the filled and the
			// following interval.
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10, TimeValueFlags.Warning);
			f.AssertDestAtWithMinMax("7:00", 10, 10, 10, TimeValueFlags.Warning);
			f.AssertDestAtWithMinMax("8:00", 10, 10, 20, TimeValueFlags.Warning | TimeValueFlags.Incomplete);
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void AggregateOutOfOrderRecordsWithinInterval()
	{
		using var f = new SeriesFixture();
		using var aggregator = new AverageAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:00", 10, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10, TimeValueFlags.Incomplete);
		});
		f.Step(2, "6:40", 40, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 10, 10, 40, TimeValueFlags.Incomplete);
		});
		// 6:20 arrives after 6:40 (out of order) but within the same interval: the interval
		// restarts and recomputes from all three source records.
		f.Step(3, "6:20", 20, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 15, 10, 40, TimeValueFlags.Incomplete);
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void FinishIntervalForcesCompletion()
	{
		using var f = new SeriesFixture();
		using var aggregator = new AverageAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:15", 10, _ =>
		{
			Assert.AreEqual(f.At("6:00"), aggregator.IntervalStart);
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10, TimeValueFlags.Incomplete);
		});
		aggregator.FinishInterval(f.At("7:00"));
		f.StepNoAdd(2, _ =>
		{
			Assert.AreEqual(f.At("7:00"), aggregator.IntervalStart);
			// 6:00 is now finished (Incomplete cleared)
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10);
			f.AssertDestEmptyAt("7:00");
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void SuppressCarryForwardForRecordAtIntervalStart()
	{
		using var f = new SeriesFixture();
		using var aggregator = new AverageAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:15", 10, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10, TimeValueFlags.Incomplete);
		});
		// 7:00 lands exactly on the interval start, so the previous interval's value is NOT carried
		// forward: 7:00 starts fresh at 20, not the carried 10.
		f.Step(2, "7:00", 20, _ =>
		{
			Assert.AreEqual(f.At("7:00"), aggregator.IntervalStart);
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10);
			f.AssertDestAtWithMinMax("7:00", 20, 20, 20, TimeValueFlags.Incomplete);
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void ResetIntervalWhenRecordArrivesAtIntervalStartAfterFinishInterval()
	{
		// FinishInterval advances the current interval to 7:00 but writes no record for it (the
		// carry-forward value alone must not produce a record). When 7:00's own first record then
		// arrives exactly at the interval start, it supersedes the carry-forward completely: the
		// interval is restarted from scratch, so value AND min/max reflect only the new record,
		// with no trace of the earlier value 10.

		using var f = new SeriesFixture();
		using var aggregator = new AverageAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:15", 10, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10, TimeValueFlags.Incomplete);
		});
		aggregator.FinishInterval(f.At("7:00"));
		f.StepNoAdd(2, _ =>
		{
			Assert.AreEqual(f.At("7:00"), aggregator.IntervalStart);
			f.AssertDestEmptyAt("7:00");
		});
		f.Step(3, "7:00", 20, _ =>
		{
			f.AssertDestAtWithMinMax("7:00", 20, 20, 20, TimeValueFlags.Incomplete);
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void ResetMissingCarryForwardWhenRecordArrivesAtIntervalStartAfterFinishInterval()
	{
		// Same as above, but the value carried into 7:00 is Missing. FinishInterval still writes no
		// record for the current interval. When the real 7:00 record arrives at the interval start,
		// it supersedes the missing carry-forward, so 7:00 is a clean 20 and is not marked Missing.

		using var f = new SeriesFixture();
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
			f.AssertDestAtWithMinMax("7:00", 20, 20, 20, TimeValueFlags.Incomplete);
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void WriteProvisionalCurrentIntervalWhenRawSourceExtendsIntoIt()
	{
		// A higher-level downsampling aggregator that is connected to the raw-source aggregator
		// (via RawSourceAggregator) must still write a provisional value for its current
		// carry-forward-only interval, because the raw source proves data already covers that
		// interval's time. The "don't write the current interval" suppression only applies when
		// nothing covers the interval at all (no own record AND no raw-source extension).

		using var f = new SeriesFixture();   // the higher-level aggregator under test
		using var g = new SeriesFixture();   // a stand-in raw-source aggregator, only its LastSourceRecordTime matters
		using var rawAggregator = new AverageAggregator(g.Source, g.Dest) { IsRawSourceAggregator = true };
		using var aggregator = new AverageAggregator(f.Source, f.Dest);
		rawAggregator.Initialize();
		aggregator.Initialize();
		aggregator.RawSourceAggregator = rawAggregator;

		f.Step(1, "6:15", 10, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10, TimeValueFlags.Incomplete);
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
			f.AssertDestAtWithMinMax("7:00", 10, 10, 10, TimeValueFlags.Incomplete);
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void IgnoreRecordOlderThanLength()
	{
		// Minimal scenario: establish state with one in-window record, then add a record from
		// before the destination's P1D length window and verify nothing changed.

		using var f = new SeriesFixture();
		using var aggregator = new AverageAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "10:15", 5, _ =>
		{
			Assert.AreEqual(f.At("10:00"), aggregator.IntervalStart);
			f.AssertDestAtWithMinMax("10:00", 5, 5, 5, TimeValueFlags.Incomplete);
		});
		f.Step(2, "-2.04:00", 99, _ =>
		{
			Assert.AreEqual(f.At("10:00"), aggregator.IntervalStart);
			f.AssertDestAtWithMinMax("10:00", 5, 5, 5, TimeValueFlags.Incomplete);
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void UpdatePastIntervalsWhenOutOfOrderEarlierTime()
	{
		// Minimal scenario: establish state at 10:15, then add an earlier in-window record at 5:15.
		// Aggregator must rewind IntervalStart to 5:00 and forward-fill intermediate intervals with
		// the earlier record's value (Average forward-fills empty intervals from the prior last
		// value).
		// Record times are deliberately a few minutes into each hour, NOT on the interval boundary;
		// otherwise the carry-forward of a previous interval's last value into the new interval
		// would not be exercised.

		// Arrange
		using var f = new SeriesFixture();
		using var aggregator = new AverageAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.AddSourceRecord("10:15", 5);
		// Just some pre-act assertions to verify the test setup
		Assert.AreEqual(f.At("10:00"), aggregator.IntervalStart);
		f.AssertDestAtWithMinMax("10:00", 5, 5, 5, TimeValueFlags.Incomplete);

		// Act
		f.AddSourceRecord("5:15", 3);

		// Assert
		Assert.AreEqual(f.At("5:00"), aggregator.IntervalStart);
		// 5:00 is finalized (no Incomplete) because LastSourceRecordTime stays at 10:15 after
		// the rewind; the aggregator sees a record after this interval, so it treats 5:00 as
		// closed.
		f.AssertDestAtWithMinMax("5:00", 3, 3, 3);
		// 6:00 to 9:00 had no source records and get forward-filled by UpdateFollowingIntervals
		// from the rewind record's value.
		f.AssertDestAtWithMinMax("6:00", 3, 3, 3);
		f.AssertDestAtWithMinMax("7:00", 3, 3, 3);
		f.AssertDestAtWithMinMax("8:00", 3, 3, 3);
		f.AssertDestAtWithMinMax("9:00", 3, 3, 3);
		// 10:00 holds value=3, min=3, max=5, and stays Incomplete:
		// - The carry-forward value at the start of 10:00 is 3 (the last value seen, from 5:15).
		// - The new record (10:15, value 5) just arrived, so the time elapsed since it is zero
		//   and it has no weight in the time-weighted average yet. Hence value=3, only the
		//   carry-forward contributes weight so far. The value will settle to the real weighted
		//   average once the next record arrives and gives the 5 a non-zero weight.
		// - min/max consider the carry-forward value 3 from the previous interval as well as
		//   the in-interval value 5, so min = 3 and max = 5.
		// - 10:15 is still the last source record, so nothing closes the interval yet: it remains
		//   Incomplete, just as it was before the earlier record was inserted. Adding a value for
		//   an earlier interval must not clear an unfinished interval's Incomplete flag.
		f.AssertDestAtWithMinMax("10:00", 3, 3, 5, TimeValueFlags.Incomplete);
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
		using var f = new SeriesFixture();
		using var aggregator = new AverageAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.AddSourceRecord("10:15", 5);
		f.AddSourceRecord("10:30", 7);
		// Just some pre-act assertions to verify the test setup: 10:15 (value=5) covers 10:15 to
		// 10:30 with weight, so the time-weighted value is 5; 10:30 (value=7) is the last source
		// record so it has no weight yet, but it still widens max to 7.
		Assert.AreEqual(f.At("10:00"), aggregator.IntervalStart);
		f.AssertDestAtWithMinMax("10:00", 5, 5, 7, TimeValueFlags.Incomplete);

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
		// (carry), max=7 (10:30). 10:30 still being the last record keeps the interval Incomplete.
		f.AssertDestAtWithMinMax("10:00", 4, 3, 7, TimeValueFlags.Incomplete);
	}

	[TestMethod]
	public void AggregateExistingData()
	{
		// Records iterated twice (once to seed source, once to feed aggregator post-Initialize),
		// so a local array beats inlining 18 records twice.

		using var f = new SeriesFixture();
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

		using var aggregator = new AverageAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		foreach (var record in records)
		{
			aggregator.Add(record);
		}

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
		f.AssertDestAtWithMinMax("15:00", 14, 14, 16, TimeValueFlags.Incomplete);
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
}
