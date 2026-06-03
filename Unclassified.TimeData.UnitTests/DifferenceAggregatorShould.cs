using Unclassified.TimeData.Aggregations;
using Unclassified.TimeData.UnitTests.Helpers;
using static Unclassified.TimeData.UnitTests.Helpers.TestHelper;

namespace Unclassified.TimeData.UnitTests;

[TestClass]
public class DifferenceAggregatorShould
{
	[TestMethod]
	public void AggregateUnratedValues()
	{
		using var f = new SeriesFixture();
		using var aggregator = new DifferenceAggregator(f.Source, f.Dest, false, null, null);
		aggregator.Initialize();
		f.CaptureDestEvents();

		// A single record cannot produce a difference, so the interval stays empty until the second.
		f.Step(1, "6:00", 20, _ =>
		{
			Assert.AreEqual(f.At("6:00"), aggregator.IntervalStart);
			f.AssertDestEmptyAt("6:00");
			// Test aggregator's RecordAdded event
			Assert.AreEqual(null, f.LastEventSender);
		});
		f.Step(2, "6:30", 10, _ =>
		{
			f.AssertDestAt("6:00", -10, TimeValueFlags.Incomplete);
			// Test aggregator's RecordAdded event
			Assert.AreEqual(f.Dest, f.LastEventSender);
			AssertRecordNoTime(new TimeValue(-10, TimeValueFlags.Incomplete), f.LastAddedRecord);
		});
		f.Step(3, "7:00", 40, _ =>
		{
			Assert.AreEqual(f.At("7:00"), aggregator.IntervalStart);
			f.AssertDestAt("6:00", -10);
			// 7:00's first difference uses the previous interval's last record (6:30, value 10) as the
			// baseline: 40 - 10 = 30.
			f.AssertDestAt("7:00", 30, TimeValueFlags.Incomplete);
		});
		f.Step(4, "7:30", 30, _ =>
		{
			f.AssertDestAt("6:00", -10);   // Unchanged
			f.AssertDestAt("7:00", 20, TimeValueFlags.Incomplete);
		});
		f.Step(5, "8:00", 50, _ =>
		{
			Assert.AreEqual(f.At("8:00"), aggregator.IntervalStart);
			f.AssertDestAt("7:00", 20);
			f.AssertDestAt("8:00", 20, TimeValueFlags.Incomplete);
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void AggregateRatedValues()
	{
		// Difference ignores rating flags (Good/Warning/Error); the differences are still computed.
		using var f = new SeriesFixture();
		using var aggregator = new DifferenceAggregator(f.Source, f.Dest, false, null, null);
		aggregator.Initialize();

		f.Step(1, "6:00", 100, _ =>
		{
			f.AssertDestEmptyAt("6:00");
		});
		f.Step(2, "6:15", 110, TimeValueFlags.Good, _ =>
		{
			f.AssertDestAt("6:00", 10, TimeValueFlags.Incomplete);
		});
		f.Step(3, "6:30", 120, TimeValueFlags.Error, _ =>
		{
			f.AssertDestAt("6:00", 20, TimeValueFlags.Incomplete);
		});
		f.Step(4, "6:45", 130, TimeValueFlags.Warning, _ =>
		{
			f.AssertDestAt("6:00", 30, TimeValueFlags.Incomplete);
		});
		f.Step(5, "7:00", 140, _ =>
		{
			f.AssertDestAt("6:00", 30);
			f.AssertDestAt("7:00", 10, TimeValueFlags.Incomplete);
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void AggregateValuesWithOtherFlags()
	{
		// Unlike ratings, Implausible and a source-provided Incomplete flag pass through.
		using var f = new SeriesFixture();
		using var aggregator = new DifferenceAggregator(f.Source, f.Dest, false, null, null);
		aggregator.Initialize();

		f.Step(1, "6:00", 100, _ =>
		{
			f.AssertDestEmptyAt("6:00");
		});
		f.Step(2, "6:15", 110, TimeValueFlags.Implausible, _ =>
		{
			f.AssertDestAt("6:00", 10, TimeValueFlags.Implausible | TimeValueFlags.Incomplete);
		});
		f.Step(3, "6:30", 120, TimeValueFlags.Incomplete, _ =>
		{
			f.AssertDestAt("6:00", 20, TimeValueFlags.Implausible | TimeValueFlags.Incomplete);
		});
		f.Step(4, "7:00", 140, _ =>
		{
			f.AssertDestAt("6:00", 20, TimeValueFlags.Implausible | TimeValueFlags.Incomplete);
			f.AssertDestAt("7:00", 20, TimeValueFlags.Incomplete);
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void AggregateWithMissingRecordInInterval()
	{
		using var f = new SeriesFixture();
		using var aggregator = new DifferenceAggregator(f.Source, f.Dest, false, null, null);
		aggregator.Initialize();

		f.Step(1, "6:00", 100, _ =>
		{
			f.AssertDestEmptyAt("6:00");
		});
		f.Step(2, "6:15", 110, _ =>
		{
			f.AssertDestAt("6:00", 10, TimeValueFlags.Incomplete);
		});
		// A missing record contributes no difference and marks the interval Incomplete.
		f.Step(3, "6:40", 999, TimeValueFlags.Missing, _ =>
		{
			f.AssertDestAt("6:00", 10, TimeValueFlags.Incomplete);
		});
		f.Step(4, "7:00", 130, _ =>
		{
			f.AssertDestAt("6:00", 10, TimeValueFlags.Incomplete);
			// 7:00's baseline (the last record before it, 6:40) is missing, so no difference can be
			// computed and the interval stays empty.
			f.AssertDestEmptyAt("7:00");
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void MarkIntervalMissingWhenAllRecordsMissing()
	{
		// Difference can only emit a record once it computes a difference between two valid records.
		// An all-missing interval therefore produces nothing at all (not even a Missing record).
		using var f = new SeriesFixture();
		using var aggregator = new DifferenceAggregator(f.Source, f.Dest, false, null, null);
		aggregator.Initialize();

		f.Step(1, "6:00", 0, TimeValueFlags.Missing, _ =>
		{
			Assert.AreEqual(f.At("6:00"), aggregator.IntervalStart);
			f.AssertDestEmptyAt("6:00");
		});
		f.Step(2, "6:30", 0, TimeValueFlags.Missing, _ =>
		{
			f.AssertDestEmptyAt("6:00");
		});
		f.Step(3, "7:00", 130, _ =>
		{
			Assert.AreEqual(f.At("7:00"), aggregator.IntervalStart);
			f.AssertDestEmptyAt("6:00");
			f.AssertDestEmptyAt("7:00");
		});
		f.Step(4, "7:30", 140, _ =>
		{
			f.AssertDestAt("7:00", 10, TimeValueFlags.Incomplete);
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void CarryMissingForwardToFollowingIntervals()
	{
		// Difference neither carries forward nor fills: skipped intervals stay empty. A missing
		// last record also breaks the baseline for the next interval after the gap.
		using var f = new SeriesFixture();
		using var aggregator = new DifferenceAggregator(f.Source, f.Dest, false, null, null);
		aggregator.Initialize();

		f.Step(1, "6:00", 100, _ =>
		{
			f.AssertDestEmptyAt("6:00");
		});
		f.Step(2, "6:15", 110, _ =>
		{
			f.AssertDestAt("6:00", 10, TimeValueFlags.Incomplete);
		});
		f.Step(3, "6:40", 999, TimeValueFlags.Missing, _ =>
		{
			f.AssertDestAt("6:00", 10, TimeValueFlags.Incomplete);
		});
		f.Step(4, "9:00", 130, _ =>
		{
			Assert.AreEqual(f.At("9:00"), aggregator.IntervalStart);
			f.AssertDestAt("6:00", 10, TimeValueFlags.Incomplete);
			f.AssertDestEmptyAt("7:00");
			f.AssertDestEmptyAt("8:00");
			f.AssertDestEmptyAt("9:00");
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void CarryForwardFromPreviousInterval()
	{
		// The previous interval's last record is the baseline for the first difference of the next
		// interval, even though that interval had only a single (non-differencable) record.
		using var f = new SeriesFixture();
		using var aggregator = new DifferenceAggregator(f.Source, f.Dest, false, null, null);
		aggregator.Initialize();

		f.Step(1, "6:15", 100, _ =>
		{
			f.AssertDestEmptyAt("6:00");
		});
		f.Step(2, "7:30", 120, _ =>
		{
			Assert.AreEqual(f.At("7:00"), aggregator.IntervalStart);
			f.AssertDestEmptyAt("6:00");
			// 7:00 difference uses the previous interval's last record (6:15, value 100) as baseline:
			// 120 - 100 = 20.
			f.AssertDestAt("7:00", 20, TimeValueFlags.Incomplete);
		});
		f.Step(3, "8:30", 150, _ =>
		{
			Assert.AreEqual(f.At("8:00"), aggregator.IntervalStart);
			f.AssertDestAt("7:00", 20);
			f.AssertDestAt("8:00", 30, TimeValueFlags.Incomplete);
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void CarryForwardAcrossSkippedIntervals()
	{
		using var f = new SeriesFixture();
		using var aggregator = new DifferenceAggregator(f.Source, f.Dest, false, null, null);
		aggregator.Initialize();

		f.Step(1, "6:15", 100, _ =>
		{
			f.AssertDestEmptyAt("6:00");
		});
		f.Step(2, "6:45", 110, _ =>
		{
			f.AssertDestAt("6:00", 10, TimeValueFlags.Incomplete);
		});
		f.Step(3, "9:30", 140, _ =>
		{
			Assert.AreEqual(f.At("9:00"), aggregator.IntervalStart);
			f.AssertDestAt("6:00", 10);
			// Skipped intervals stay empty; the baseline (6:45, value 110) still spans the gap, so
			// 9:00's difference is 140 - 110 = 30.
			f.AssertDestEmptyAt("7:00");
			f.AssertDestEmptyAt("8:00");
			f.AssertDestAt("9:00", 30, TimeValueFlags.Incomplete);
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void AggregateOutOfOrderRecordsWithinInterval()
	{
		using var f = new SeriesFixture();
		using var aggregator = new DifferenceAggregator(f.Source, f.Dest, false, null, null);
		aggregator.Initialize();

		f.Step(1, "6:20", 100, _ =>
		{
			f.AssertDestEmptyAt("6:00");
		});
		f.Step(2, "6:40", 130, _ =>
		{
			f.AssertDestAt("6:00", 30, TimeValueFlags.Incomplete);
		});
		// 6:10 (value 90) arrives after 6:40 (out of order) and is earlier than the previous
		// baseline, so the interval restarts and the difference is recomputed from the new earliest
		// record: 130 - 90 = 40.
		f.Step(3, "6:10", 90, _ =>
		{
			f.AssertDestAt("6:00", 40, TimeValueFlags.Incomplete);
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void FinishIntervalForcesCompletion()
	{
		using var f = new SeriesFixture();
		using var aggregator = new DifferenceAggregator(f.Source, f.Dest, false, null, null);
		aggregator.Initialize();

		f.Step(1, "6:15", 100, _ =>
		{
			f.AssertDestEmptyAt("6:00");
		});
		f.Step(2, "6:45", 110, _ =>
		{
			Assert.AreEqual(f.At("6:00"), aggregator.IntervalStart);
			f.AssertDestAt("6:00", 10, TimeValueFlags.Incomplete);
		});
		aggregator.FinishInterval(f.At("7:00"));
		f.StepNoAdd(3, _ =>
		{
			Assert.AreEqual(f.At("7:00"), aggregator.IntervalStart);
			// 6:00 is finished (Incomplete cleared). The new interval 7:00 has no records of its
			// own, so no difference is produced.
			f.AssertDestAt("6:00", 10);
			f.AssertDestEmptyAt("7:00");
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void SuppressCarryForwardForRecordAtIntervalStart()
	{
		// A record exactly on the interval start still differences against the previous interval's
		// last record (baseline): 130 - 110 = 20, not zero.
		using var f = new SeriesFixture();
		using var aggregator = new DifferenceAggregator(f.Source, f.Dest, false, null, null);
		aggregator.Initialize();

		f.Step(1, "6:15", 100, _ =>
		{
			f.AssertDestEmptyAt("6:00");
		});
		f.Step(2, "6:45", 110, _ =>
		{
			f.AssertDestAt("6:00", 10, TimeValueFlags.Incomplete);
		});
		f.Step(3, "7:00", 130, _ =>
		{
			Assert.AreEqual(f.At("7:00"), aggregator.IntervalStart);
			f.AssertDestAt("6:00", 10);
			f.AssertDestAt("7:00", 20, TimeValueFlags.Incomplete);
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void IgnoreChangesExceedingMaxChangeRate()
	{
		// maxPositiveChangeRate = 1 per second. The 6:15 -> 6:30 jump (+9890 over 900 s = 10.99/s)
		// exceeds the limit and is excluded; the slow changes around it are still counted.
		using var f = new SeriesFixture();
		using var aggregator = new DifferenceAggregator(f.Source, f.Dest, false, 1.0, 1.0);
		aggregator.Initialize();

		f.Step(1, "6:00", 100, _ =>
		{
			f.AssertDestEmptyAt("6:00");
		});
		f.Step(2, "6:15", 110, _ =>
		{
			f.AssertDestAt("6:00", 10, TimeValueFlags.Incomplete);
		});
		f.Step(3, "6:30", 10000, _ =>
		{
			f.AssertDestAt("6:00", 10, TimeValueFlags.Incomplete);
		});
		f.Step(4, "6:45", 10010, _ =>
		{
			f.AssertDestAt("6:00", 20, TimeValueFlags.Incomplete);
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void IgnoreNegativeChange()
	{
		using var f = new SeriesFixture();
		using var aggregator = new DifferenceAggregator(f.Source, f.Dest, false, null, 0);
		aggregator.Initialize();

		f.Step(1, "6:00", 100, _ =>
		{
			f.AssertDestEmptyAt("6:00");
		});
		f.Step(2, "6:15", 110, _ =>
		{
			f.AssertDestAt("6:00", 10, TimeValueFlags.Incomplete);
		});
		f.Step(3, "6:30", 20, _ =>
		{
			// Negative change ignored, could be counter replacement
			f.AssertDestAt("6:00", 10, TimeValueFlags.Incomplete);
		});
		f.Step(4, "6:45", 30, _ =>
		{
			f.AssertDestAt("6:00", 20, TimeValueFlags.Incomplete);
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void NegateDifferences()
	{
		// With NegateDifferences, a falling counter produces positive differences.
		using var f = new SeriesFixture();
		using var aggregator = new DifferenceAggregator(f.Source, f.Dest, true, null, null);
		aggregator.Initialize();

		f.Step(1, "6:00", 100, _ =>
		{
			f.AssertDestEmptyAt("6:00");
		});
		f.Step(2, "6:15", 90, _ =>
		{
			f.AssertDestAt("6:00", 10, TimeValueFlags.Incomplete);
		});
		f.Step(3, "6:30", 70, _ =>
		{
			f.AssertDestAt("6:00", 30, TimeValueFlags.Incomplete);
		});

		f.AssertAllStepsPassed();
	}

	// TODO: Remove after reviewing above new tests
	//[TestMethod]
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
			f.AssertDestAt("6:00", 1, TimeValueFlags.Incomplete);
		});
		f.Step(2, "7:00", 3, _ =>
		{
			Assert.AreEqual(f.At("7:00"), aggregator.IntervalStart);
			f.AssertDestAt("6:00", 1);
			f.AssertDestAt("7:00", 1, TimeValueFlags.Incomplete);
		});
		f.Step(3, "7:30", 4, _ =>
		{
			Assert.AreEqual(f.At("7:00"), aggregator.IntervalStart);
			f.AssertDestAt("6:00", 1);
			f.AssertDestAt("7:00", 2, TimeValueFlags.Incomplete);
		});
		f.Step(4, "8:00", 5, _ =>
		{
			Assert.AreEqual(f.At("8:00"), aggregator.IntervalStart);
			f.AssertDestAt("6:00", 1);
			f.AssertDestAt("7:00", 2);
			f.AssertDestAt("8:00", 1, TimeValueFlags.Incomplete);
		});
		// step 5: no asserts in original test
		f.Step(5, "8:15", 6, _ => { });
		f.Step(6, "8:30", 7, _ =>
		{
			Assert.AreEqual(f.At("8:00"), aggregator.IntervalStart);
			f.AssertDestAt("8:00", 3, TimeValueFlags.Incomplete);
		});
		f.Step(7, "8:30", 8, _ =>
		{
			Assert.AreEqual(f.At("8:00"), aggregator.IntervalStart);
			f.AssertDestAt("8:00", 4, TimeValueFlags.Incomplete);
		});
		f.Step(8, "8:15", 9, _ =>
		{
			Assert.AreEqual(f.At("8:00"), aggregator.IntervalStart);
			f.AssertDestAt("8:00", 4, TimeValueFlags.Incomplete);
		});
		f.Step(9, "8:45", 10, _ =>
		{
			Assert.AreEqual(f.At("8:00"), aggregator.IntervalStart);
			f.AssertDestAt("8:00", 6, TimeValueFlags.Incomplete);
		});
		f.Step(10, "9:15", 11, _ =>
		{
			Assert.AreEqual(f.At("9:00"), aggregator.IntervalStart);
			f.AssertDestAt("8:00", 6);
			f.AssertDestAt("9:00", 1, TimeValueFlags.Incomplete);
		});
		f.Step(11, "9:30", 12, _ =>
		{
			Assert.AreEqual(f.At("9:00"), aggregator.IntervalStart);
			f.AssertDestAt("9:00", 2, TimeValueFlags.Incomplete);
		});
		f.Step(12, "13:30", 13, _ =>
		{
			Assert.AreEqual(f.At("13:00"), aggregator.IntervalStart);
			f.AssertDestAt("9:00", 2);
			f.AssertDestEmptyAt("10:00");
			f.AssertDestEmptyAt("11:00");
			f.AssertDestEmptyAt("12:00");
			f.AssertDestAt("13:00", 1, TimeValueFlags.Incomplete);
			f.AssertDestEmptyAt("14:00");
		});
		f.Step(13, "14:00", 14, _ =>
		{
			Assert.AreEqual(f.At("14:00"), aggregator.IntervalStart);
			f.AssertDestEmptyAt("12:00");
			f.AssertDestAt("13:00", 1);
			f.AssertDestAt("14:00", 1, TimeValueFlags.Incomplete);
		});
		f.Step(14, "10:12", 15, _ =>
		{
			Assert.AreEqual(f.At("10:00"), aggregator.IntervalStart);
			f.AssertDestAt("10:00", 3);
			f.AssertDestEmptyAt("11:00");
			f.AssertDestEmptyAt("12:00");
			f.AssertDestAt("13:00", -2);
		});
		f.Step(15, "15:45", 16, _ =>
		{
			Assert.AreEqual(f.At("15:00"), aggregator.IntervalStart);
			f.AssertDestAt("13:00", -2);
			f.AssertDestAt("14:00", 1);
			f.AssertDestAt("15:00", 2, TimeValueFlags.Incomplete);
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
		f.AssertDestAt("10:00", 5, TimeValueFlags.Incomplete);

		f.AddSourceRecord("-2.04:00", 999);

		Assert.AreEqual(f.At("10:00"), aggregator.IntervalStart);
		f.AssertDestAt("10:00", 5, TimeValueFlags.Incomplete);
	}

	[TestMethod]
	public void UpdatePastIntervalsWhenOutOfOrderEarlierTime()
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
		f.AssertDestAt("10:00", 55, TimeValueFlags.Incomplete);
	}

	// TODO: Remove after reviewing above new tests
	//[TestMethod]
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
			f.AssertDestAt("6:00", 0, TimeValueFlags.Incomplete);
		});
		f.Step(4, "7:30", 4, _ =>
		{
			Assert.AreEqual(f.At("7:00"), aggregator.IntervalStart);
			f.AssertDestAt("6:00", 0, TimeValueFlags.Incomplete);
			f.AssertDestAt("7:00", 1, TimeValueFlags.Incomplete);
		});
		f.Step(5, "8:00", 5, TimeValueFlags.Missing, _ =>
		{
			Assert.AreEqual(f.At("8:00"), aggregator.IntervalStart);
			f.AssertDestAt("7:00", 1);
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
			f.AssertDestAt("10:00", 0, TimeValueFlags.Incomplete);

			// Simulate delay and finish current interval as the next one starts
			aggregator.FinishInterval(f.At("11:00"));

			// TODO: First clean up TimeValueFlags, then aggregator, then this test
			//f.AssertDestAt("10:00", 0, TimeValueFlags.Incomplete);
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

		f.AssertDestEmptyAt("1:00");
		f.AssertDestAt("2:00", 1);
		f.AssertDestEmptyAt("3:00");
		f.AssertDestEmptyAt("4:00");
		f.AssertDestEmptyAt("5:00");
		f.AssertDestAt("6:00", -16);
		f.AssertDestAt("7:00", 2);
		f.AssertDestAt("8:00", 6);
		f.AssertDestAt("9:00", 2);
		f.AssertDestAt("10:00", 3);
		f.AssertDestEmptyAt("11:00");
		f.AssertDestEmptyAt("12:00");
		f.AssertDestAt("13:00", -2);
		f.AssertDestAt("14:00", 1);
		f.AssertDestAt("15:00", 2, TimeValueFlags.Incomplete);
	}
}
