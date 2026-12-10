using Unclassified.TimeData.Aggregations;
using static Unclassified.TimeData.UnitTests.TestSupport.TestHelper;

namespace Unclassified.TimeData.UnitTests.Aggregations;

/// <summary>
/// Tests for behavior specific to <see cref="DifferenceAggregator"/>.
/// </summary>
[TestClass]
public class DifferenceAggregatorShould
{
	/// <summary>
	/// Checks that unrated values give each interval the difference from the previous record to its
	/// last record, Provisional until the interval is finished.
	/// </summary>
	[TestMethod]
	public void AggregateUnratedValues()
	{
		using var f = new SeriesFixture();
		using var aggregator = new DifferenceAggregator(f.Source, f.Dest);
		aggregator.Initialize();
		f.CaptureDestEvents();

		// A single record cannot produce a difference, so the interval stays empty until the second.
		f.Step(1, "6:00", 20, _ =>
		{
			Assert.AreEqual(f.At("6:00"), aggregator.IntervalStart);
			f.AssertDestEmptyAt("6:00");
			// Test aggregator's RecordAdded event (no event raised yet)
			Assert.IsNull(f.LastEventSender);
		});
		f.Step(2, "6:30", 10, _ =>
		{
			f.AssertDestAt("6:00", -10, TimeValueFlags.Provisional);
			// Test aggregator's RecordAdded event
			Assert.AreEqual(f.Dest, f.LastEventSender);
			AssertRecordNoTime(new TimeValue(-10, TimeValueFlags.Provisional), f.LastAddedRecord);
		});
		f.Step(3, "7:00", 40, _ =>
		{
			Assert.AreEqual(f.At("7:00"), aggregator.IntervalStart);
			f.AssertDestAt("6:00", -10);
			// 7:00's first difference uses the previous interval's last record (6:30, value 10) as
			// the baseline: 40 - 10 = 30.
			f.AssertDestAt("7:00", 30, TimeValueFlags.Provisional);
		});
		f.Step(4, "7:30", 30, _ =>
		{
			f.AssertDestAt("6:00", -10);   // Unchanged
			f.AssertDestAt("7:00", 20, TimeValueFlags.Provisional);
		});
		f.Step(5, "8:00", 50, _ =>
		{
			Assert.AreEqual(f.At("8:00"), aggregator.IntervalStart);
			f.AssertDestAt("7:00", 20);
			f.AssertDestAt("8:00", 20, TimeValueFlags.Provisional);
		});

		f.AssertAllStepsPassed();
	}

	/// <summary>
	/// Same scenario as <see cref="AggregateUnratedValues"/>, but the source carries a deviating
	/// min/max range (±5) around each main value. Difference reads only the main Value, so the
	/// result is identical; the min/max range is ignored.
	/// </summary>
	[TestMethod]
	public void AggregateSourceWithMinMaxValues()
	{
		using var f = new SeriesFixture(
			SeriesFixture.DefaultHourlySourceConfigWithMinMax(),
			SeriesFixture.DefaultHourlyDestConfigWithMinMax());
		using var aggregator = new DifferenceAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		// A single record cannot produce a difference, so the interval stays empty until the second.
		f.Step(1, "6:00", 20, 15, 25, _ =>
		{
			Assert.AreEqual(f.At("6:00"), aggregator.IntervalStart);
			f.AssertDestEmptyAt("6:00");
		});
		f.Step(2, "6:30", 10, 5, 15, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", -10, -10, -10, TimeValueFlags.Provisional);
		});
		f.Step(3, "7:00", 40, 35, 45, _ =>
		{
			Assert.AreEqual(f.At("7:00"), aggregator.IntervalStart);
			f.AssertDestAtWithMinMax("6:00", -10, -10, -10);
			// 7:00's first difference uses the previous interval's last record (6:30, value 10) as
			// the baseline: 40 - 10 = 30.
			f.AssertDestAtWithMinMax("7:00", 30, 30, 30, TimeValueFlags.Provisional);
		});
		f.Step(4, "7:30", 30, 25, 35, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", -10, -10, -10);   // Unchanged
			f.AssertDestAtWithMinMax("7:00", 20, 20, 20, TimeValueFlags.Provisional);
		});
		f.Step(5, "8:00", 50, 45, 55, _ =>
		{
			Assert.AreEqual(f.At("8:00"), aggregator.IntervalStart);
			f.AssertDestAtWithMinMax("7:00", 20, 20, 20);
			f.AssertDestAtWithMinMax("8:00", 20, 20, 20, TimeValueFlags.Provisional);
		});

		f.AssertAllStepsPassed();
	}

	/// <summary>
	/// Difference ignores rating flags (Good/Warning/Error); the differences are still computed.
	/// </summary>
	[TestMethod]
	public void AggregateRatedValues()
	{
		using var f = new SeriesFixture();
		using var aggregator = new DifferenceAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:00", 100, _ =>
		{
			f.AssertDestEmptyAt("6:00");
		});
		f.Step(2, "6:15", 110, TimeValueFlags.Good, _ =>
		{
			f.AssertDestAt("6:00", 10, TimeValueFlags.Provisional);
		});
		f.Step(3, "6:30", 120, TimeValueFlags.Error, _ =>
		{
			f.AssertDestAt("6:00", 20, TimeValueFlags.Provisional);
		});
		f.Step(4, "6:45", 130, TimeValueFlags.Warning, _ =>
		{
			f.AssertDestAt("6:00", 30, TimeValueFlags.Provisional);
		});
		f.Step(5, "7:00", 140, _ =>
		{
			f.AssertDestAt("6:00", 30);
			f.AssertDestAt("7:00", 10, TimeValueFlags.Provisional);
		});

		f.AssertAllStepsPassed();
	}

	/// <summary>
	/// Unlike ratings, Implausible and a source-provided Incomplete flag pass through to the result.
	/// </summary>
	[TestMethod]
	public void AggregateValuesWithOtherFlags()
	{
		using var f = new SeriesFixture();
		using var aggregator = new DifferenceAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:00", 100, _ =>
		{
			f.AssertDestEmptyAt("6:00");
		});
		f.Step(2, "6:15", 110, TimeValueFlags.Implausible, _ =>
		{
			f.AssertDestAt("6:00", 10, TimeValueFlags.Implausible | TimeValueFlags.Provisional);
		});
		f.Step(3, "6:30", 120, TimeValueFlags.Incomplete, _ =>
		{
			f.AssertDestAt("6:00", 20, TimeValueFlags.Implausible | TimeValueFlags.Incomplete | TimeValueFlags.Provisional);
		});
		f.Step(4, "7:00", 140, _ =>
		{
			f.AssertDestAt("6:00", 20, TimeValueFlags.Implausible | TimeValueFlags.Incomplete);
			f.AssertDestAt("7:00", 20, TimeValueFlags.Provisional);
		});

		f.AssertAllStepsPassed();
	}

	/// <summary>
	/// Checks that a missing record within an interval contributes no difference but marks the
	/// interval Incomplete, and leaves the next record without a baseline.
	/// </summary>
	[TestMethod]
	public void AggregateWithMissingRecordInInterval()
	{
		using var f = new SeriesFixture();
		using var aggregator = new DifferenceAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:00", 100, _ =>
		{
			f.AssertDestEmptyAt("6:00");
		});
		f.Step(2, "6:15", 110, _ =>
		{
			f.AssertDestAt("6:00", 10, TimeValueFlags.Provisional);
		});
		// A missing record contributes no difference and marks the interval Incomplete.
		f.Step(3, "6:40", 999, TimeValueFlags.Missing, _ =>
		{
			f.AssertDestAt("6:00", 10, TimeValueFlags.Incomplete | TimeValueFlags.Provisional);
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

	/// <summary>
	/// Checks that a missing record before the first pair of valid records leaves the interval empty
	/// until that pair, whose difference is then marked Incomplete.
	/// </summary>
	[TestMethod]
	public void AggregateWithMissingRecordBeforeFirstPair()
	{
		using var f = new SeriesFixture();
		using var aggregator = new DifferenceAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:00", 100, _ =>
		{
			f.AssertDestEmptyAt("6:00");
		});
		// Missing record before the first pair: no difference available
		f.Step(2, "6:15", 999, TimeValueFlags.Missing, _ =>
		{
			f.AssertDestEmptyAt("6:00");
		});
		f.Step(3, "6:30", 110, _ =>
		{
			f.AssertDestEmptyAt("6:00");
		});
		f.Step(4, "6:45", 130, _ =>
		{
			// First valid pair: 6:30 to 6:45. The missing record keeps the interval Incomplete.
			f.AssertDestAt("6:00", 20, TimeValueFlags.Incomplete | TimeValueFlags.Provisional);
		});

		f.AssertAllStepsPassed();
	}

	/// <summary>
	/// Difference can only emit a record once it computes a difference between two valid records,
	/// so an all-missing interval produces nothing at all (not even a Missing record).
	/// </summary>
	[TestMethod]
	public void MarkIntervalMissingWhenAllRecordsMissing()
	{
		using var f = new SeriesFixture();
		using var aggregator = new DifferenceAggregator(f.Source, f.Dest);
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
			f.AssertDestAt("7:00", 10, TimeValueFlags.Provisional);
		});

		f.AssertAllStepsPassed();
	}

	/// <summary>
	/// Difference neither carries forward nor fills: skipped intervals stay empty, and a missing
	/// last record also breaks the baseline for the next interval after the gap.
	/// </summary>
	[TestMethod]
	public void NotCarryMissingForwardToFollowingIntervals()
	{
		using var f = new SeriesFixture();
		using var aggregator = new DifferenceAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:00", 100, _ =>
		{
			f.AssertDestEmptyAt("6:00");
		});
		f.Step(2, "6:15", 110, _ =>
		{
			f.AssertDestAt("6:00", 10, TimeValueFlags.Provisional);
		});
		f.Step(3, "6:40", 999, TimeValueFlags.Missing, _ =>
		{
			f.AssertDestAt("6:00", 10, TimeValueFlags.Incomplete | TimeValueFlags.Provisional);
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

	/// <summary>
	/// With SkipMissingRecords, a missing record inside an interval is ignored entirely: the
	/// difference spans it using the last valid record as baseline, and no Incomplete flag is set.
	/// </summary>
	[TestMethod]
	public void SkipMissingRecordWithinInterval()
	{
		using var f = new SeriesFixture();
		using var aggregator = new DifferenceAggregator(f.Source, f.Dest) { SkipMissingRecords = true };
		aggregator.Initialize();

		f.Step(1, "6:00", 100, _ =>
		{
			f.AssertDestEmptyAt("6:00");
		});
		f.Step(2, "6:15", 110, _ =>
		{
			f.AssertDestAt("6:00", 10, TimeValueFlags.Provisional);
		});
		// The missing record is skipped: no difference and, unlike the default behavior, no Incomplete.
		f.Step(3, "6:30", 999, TimeValueFlags.Missing, _ =>
		{
			f.AssertDestAt("6:00", 10, TimeValueFlags.Provisional);
		});
		// 6:45 differences against the last valid record (6:15, value 110), spanning the missing
		// 6:30: 130 - 110 = 20, accumulated to 10 + 20 = 30.
		f.Step(4, "6:45", 130, _ =>
		{
			f.AssertDestAt("6:00", 30, TimeValueFlags.Provisional);
		});

		f.AssertAllStepsPassed();
	}

	/// <summary>
	/// With SkipMissingRecords, a missing record as the previous interval's last record is skipped
	/// when the next interval looks back for its baseline, so the difference spans the interval
	/// boundary and the finished interval keeps no Incomplete flag.
	/// </summary>
	[TestMethod]
	public void SkipMissingRecordAsBaselineFromPreviousInterval()
	{
		using var f = new SeriesFixture();
		using var aggregator = new DifferenceAggregator(f.Source, f.Dest) { SkipMissingRecords = true };
		aggregator.Initialize();

		f.Step(1, "6:00", 100, _ =>
		{
			f.AssertDestEmptyAt("6:00");
		});
		f.Step(2, "6:15", 110, _ =>
		{
			f.AssertDestAt("6:00", 10, TimeValueFlags.Provisional);
		});
		f.Step(3, "6:30", 999, TimeValueFlags.Missing, _ =>
		{
			f.AssertDestAt("6:00", 10, TimeValueFlags.Provisional);
		});
		f.Step(4, "7:00", 130, _ =>
		{
			Assert.AreEqual(f.At("7:00"), aggregator.IntervalStart);
			// 6:00 is finished without an Incomplete flag despite the skipped missing record.
			f.AssertDestAt("6:00", 10);
			// 7:00's baseline is the last valid record (6:15, value 110), skipping the missing
			// 6:30: 130 - 110 = 20.
			f.AssertDestAt("7:00", 20, TimeValueFlags.Provisional);
		});

		f.AssertAllStepsPassed();
	}

	/// <summary>
	/// Several consecutive missing records are all skipped; the difference still uses the last
	/// valid record before them as baseline.
	/// </summary>
	[TestMethod]
	public void SkipConsecutiveMissingRecords()
	{
		using var f = new SeriesFixture();
		using var aggregator = new DifferenceAggregator(f.Source, f.Dest) { SkipMissingRecords = true };
		aggregator.Initialize();

		f.Step(1, "6:00", 100, _ =>
		{
			f.AssertDestEmptyAt("6:00");
		});
		f.Step(2, "6:15", 110, _ =>
		{
			f.AssertDestAt("6:00", 10, TimeValueFlags.Provisional);
		});
		f.Step(3, "6:30", 999, TimeValueFlags.Missing, _ =>
		{
			f.AssertDestAt("6:00", 10, TimeValueFlags.Provisional);
		});
		f.Step(4, "6:40", 999, TimeValueFlags.Missing, _ =>
		{
			f.AssertDestAt("6:00", 10, TimeValueFlags.Provisional);
		});
		// 6:50 differences against 6:15 (value 110), spanning both missing records: 130 - 110 = 20,
		// accumulated to 10 + 20 = 30.
		f.Step(5, "6:50", 130, _ =>
		{
			f.AssertDestAt("6:00", 30, TimeValueFlags.Provisional);
		});

		f.AssertAllStepsPassed();
	}

	/// <summary>
	/// An interval whose only record is missing produces nothing (and no Missing flag) but does not
	/// break the baseline: the next valid record still differences against the last valid record
	/// from before the all-missing interval.
	/// </summary>
	[TestMethod]
	public void SkipAllMissingIntervalWithoutBreakingBaseline()
	{
		using var f = new SeriesFixture();
		using var aggregator = new DifferenceAggregator(f.Source, f.Dest) { SkipMissingRecords = true };
		aggregator.Initialize();

		f.Step(1, "6:15", 100, _ =>
		{
			f.AssertDestEmptyAt("6:00");
		});
		f.Step(2, "6:45", 110, _ =>
		{
			f.AssertDestAt("6:00", 10, TimeValueFlags.Provisional);
		});
		// The 7:00 interval holds only a missing record, so it produces nothing and is not marked Missing.
		f.Step(3, "7:30", 999, TimeValueFlags.Missing, _ =>
		{
			Assert.AreEqual(f.At("7:00"), aggregator.IntervalStart);
			f.AssertDestAt("6:00", 10);
			f.AssertDestEmptyAt("7:00");
		});
		f.Step(4, "8:30", 130, _ =>
		{
			Assert.AreEqual(f.At("8:00"), aggregator.IntervalStart);
			f.AssertDestEmptyAt("7:00");
			// 8:00's baseline is the last valid record (6:45, value 110), spanning the all-missing
			// 7:00 interval: 130 - 110 = 20.
			f.AssertDestAt("8:00", 20, TimeValueFlags.Provisional);
		});

		f.AssertAllStepsPassed();
	}

	/// <summary>
	/// A run of missing records longer than the baseline look-back batch is still skipped
	/// completely: the next valid record differences against the last valid record from before the
	/// run.
	/// </summary>
	[TestMethod]
	public void SkipManyConsecutiveMissingRecords()
	{
		using var f = new SeriesFixture();
		using var aggregator = new DifferenceAggregator(f.Source, f.Dest) { SkipMissingRecords = true };
		aggregator.Initialize();

		f.AddSourceRecord("6:00", 100);
		// More missing records than the look-back batch size, so seeding the next interval's
		// baseline has to scan back across several batches to find the last valid record.
		foreach (int minute in Enumerable.Range(1, 20))
		{
			f.AddSourceRecord($"6:{minute:00}", 999, TimeValueFlags.Missing);
		}
		f.AddSourceRecord("7:00", 130);

		// 6:00 has only one valid record, so it never produces a difference.
		f.AssertDestEmptyAt("6:00");
		Assert.AreEqual(f.At("7:00"), aggregator.IntervalStart);
		// 7:00 differences against the last valid record before the missing run (6:00, value 100):
		// 130 - 100 = 30.
		f.AssertDestAt("7:00", 30, TimeValueFlags.Provisional);
	}

	/// <summary>
	/// The previous interval's last record is the baseline for the first difference of the next
	/// interval, even when that interval held only a single (non-differencable) record.
	/// </summary>
	[TestMethod]
	public void NotCarryForwardFromPreviousInterval()
	{
		using var f = new SeriesFixture();
		using var aggregator = new DifferenceAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:15", 100, _ =>
		{
			f.AssertDestEmptyAt("6:00");
		});
		f.Step(2, "7:30", 120, _ =>
		{
			Assert.AreEqual(f.At("7:00"), aggregator.IntervalStart);
			f.AssertDestEmptyAt("6:00");
			// 7:00 difference uses the previous interval's last record (6:15, value 100) as
			// baseline: 120 - 100 = 20.
			f.AssertDestAt("7:00", 20, TimeValueFlags.Provisional);
		});
		f.Step(3, "8:30", 150, _ =>
		{
			Assert.AreEqual(f.At("8:00"), aggregator.IntervalStart);
			f.AssertDestAt("7:00", 20);
			f.AssertDestAt("8:00", 30, TimeValueFlags.Provisional);
		});

		f.AssertAllStepsPassed();
	}

	/// <summary>
	/// Checks that intervals without records are not filled and stay empty, while the last record
	/// before them stays the baseline for the next difference.
	/// </summary>
	[TestMethod]
	public void NotCarryForwardAcrossSkippedIntervals()
	{
		using var f = new SeriesFixture();
		using var aggregator = new DifferenceAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:15", 100, _ =>
		{
			f.AssertDestEmptyAt("6:00");
		});
		f.Step(2, "6:45", 110, _ =>
		{
			f.AssertDestAt("6:00", 10, TimeValueFlags.Provisional);
		});
		f.Step(3, "9:30", 140, _ =>
		{
			Assert.AreEqual(f.At("9:00"), aggregator.IntervalStart);
			f.AssertDestAt("6:00", 10);
			// Skipped intervals stay empty; the baseline (6:45, value 110) still spans the gap, so
			// 9:00's difference is 140 - 110 = 30.
			f.AssertDestEmptyAt("7:00");
			f.AssertDestEmptyAt("8:00");
			f.AssertDestAt("9:00", 30, TimeValueFlags.Provisional);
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
		using var f = new SeriesFixture();
		using var aggregator = new DifferenceAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:20", 100, _ =>
		{
			f.AssertDestEmptyAt("6:00");
		});
		f.Step(2, "6:40", 130, _ =>
		{
			f.AssertDestAt("6:00", 30, TimeValueFlags.Provisional);
		});
		// 6:10 (value 90) arrives after 6:40 (out of order) and is earlier than the previous
		// baseline, so the interval restarts and the difference is recomputed from the new earliest
		// record: 130 - 90 = 40.
		f.Step(3, "6:10", 90, _ =>
		{
			f.AssertDestAt("6:00", 40, TimeValueFlags.Provisional);
		});
		// Replace the 6:10 baseline record (value 90) with a new value: the difference is
		// recomputed against the new baseline (130 - 80 = 50), proving the old baseline is erased.
		f.Step(4, "6:10", 80, _ =>
		{
			f.AssertDestAt("6:00", 50, TimeValueFlags.Provisional);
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
		using var f = new SeriesFixture();
		using var aggregator = new DifferenceAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:15", 100, _ =>
		{
			f.AssertDestEmptyAt("6:00");
		});
		f.Step(2, "6:45", 110, _ =>
		{
			Assert.AreEqual(f.At("6:00"), aggregator.IntervalStart);
			f.AssertDestAt("6:00", 10, TimeValueFlags.Provisional);
		});
		aggregator.FinishInterval(f.At("7:00"));
		f.StepNoAdd(3, _ =>
		{
			Assert.AreEqual(f.At("7:00"), aggregator.IntervalStart);
			// 6:00 is finished (Provisional cleared).
			f.AssertDestAt("6:00", 10);
			// The new interval 7:00 has no records of its own, so no difference is produced.
			f.AssertDestEmptyAt("7:00");
		});

		f.AssertAllStepsPassed();
	}

	/// <summary>
	/// Difference writes nothing for intervals without their own records (FillsEmptyIntervals is
	/// false), so when the last source record is far in the past, FinishInterval jumps straight to
	/// the target interval instead of stepping through every empty one. The result is the same
	/// either way: the last interval with data is finalized, the gap stays empty, and the state
	/// advances to the target so a later live record still differences against the pre-gap
	/// baseline.
	/// </summary>
	[TestMethod]
	public void FinishIntervalSkipsEmptyGapForAbandonedSource()
	{
		using var f = new SeriesFixture(
			sourceFactory: (dir, prefix, cfg, clock) => new CountingFlexibleTimeSeries(dir, prefix, cfg, clock));
		var spy = (CountingFlexibleTimeSeries)f.Source;
		using var aggregator = new DifferenceAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.AddSourceRecord("6:10", 100);
		f.AddSourceRecord("6:40", 120);

		// A per-interval walk would query the source once per skipped interval; the jump only a
		// constant number of times. The gap stays within the destination's one-day length so the 6:00
		// and 23:00 records can coexist.
		spy.ResetCounts();
		aggregator.FinishInterval(f.At("23:00"));

		// The interval with data is finalized (120 - 100 = 20); the empty gap up to now stays empty.
		Assert.AreEqual(f.At("23:00"), aggregator.IntervalStart);
		f.AssertDestAt("6:00", 20);
		f.AssertDestEmptyAt("7:00");
		f.AssertDestEmptyAt("15:00");
		f.AssertDestEmptyAt("23:00");
		Assert.IsLessThanOrEqualTo(
			2, spy.GetRangeCallCount,
			$"expected O(1) source range queries for the empty gap, but GetRange was called {spy.GetRangeCallCount} times");

		// The state advanced to the target interval, so a later live record differences against the
		// pre-gap baseline (6:40, value 120): 125 - 120 = 5.
		f.AddSourceRecord("23:15", 125);
		Assert.AreEqual(f.At("23:00"), aggregator.IntervalStart);
		f.AssertDestAt("23:00", 5, TimeValueFlags.Provisional);
	}

	/// <summary>
	/// A record exactly on the interval start still differences against the previous interval's
	/// last record (the baseline), so the result is the actual difference, not zero.
	/// </summary>
	[TestMethod]
	public void SuppressCarryForwardForRecordAtIntervalStart()
	{
		using var f = new SeriesFixture();
		using var aggregator = new DifferenceAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:15", 100, _ =>
		{
			f.AssertDestEmptyAt("6:00");
		});
		f.Step(2, "6:45", 110, _ =>
		{
			f.AssertDestAt("6:00", 10, TimeValueFlags.Provisional);
		});
		f.Step(3, "7:00", 130, _ =>
		{
			Assert.AreEqual(f.At("7:00"), aggregator.IntervalStart);
			f.AssertDestAt("6:00", 10);
			f.AssertDestAt("7:00", 20, TimeValueFlags.Provisional);
		});

		f.AssertAllStepsPassed();
	}

	/// <summary>
	/// maxPositiveChangeRate is 1 per second: the 6:15→6:30 jump (≈11/s) exceeds the limit and is
	/// excluded, while the slower changes around it are still counted.
	/// </summary>
	[TestMethod]
	public void IgnoreChangesExceedingMaxChangeRate()
	{
		using var f = new SeriesFixture();
		using var aggregator = new DifferenceAggregator(f.Source, f.Dest) { MaxPositiveChangeRate = 1.0, MaxNegativeChangeRate = 1.0 };
		aggregator.Initialize();

		f.Step(1, "6:00", 100, _ =>
		{
			f.AssertDestEmptyAt("6:00");
		});
		f.Step(2, "6:15", 110, _ =>
		{
			f.AssertDestAt("6:00", 10, TimeValueFlags.Provisional);
		});
		f.Step(3, "6:30", 10000, _ =>
		{
			// The ignored change is excluded from the difference, marking the interval Incomplete.
			f.AssertDestAt("6:00", 10, TimeValueFlags.Incomplete | TimeValueFlags.Provisional);
		});
		f.Step(4, "6:45", 10010, _ =>
		{
			f.AssertDestAt("6:00", 20, TimeValueFlags.Incomplete | TimeValueFlags.Provisional);
		});

		f.AssertAllStepsPassed();
	}

	/// <summary>
	/// Checks that with a MaxNegativeChangeRate of zero a falling value is left out of the
	/// difference and marks the interval Incomplete.
	/// </summary>
	[TestMethod]
	public void IgnoreNegativeChange()
	{
		using var f = new SeriesFixture();
		using var aggregator = new DifferenceAggregator(f.Source, f.Dest) { MaxNegativeChangeRate = 0 };
		aggregator.Initialize();

		f.Step(1, "6:00", 100, _ =>
		{
			f.AssertDestEmptyAt("6:00");
		});
		f.Step(2, "6:15", 110, _ =>
		{
			f.AssertDestAt("6:00", 10, TimeValueFlags.Provisional);
		});
		f.Step(3, "6:30", 20, _ =>
		{
			// Negative change ignored, could be counter replacement. The ignored change is excluded
			// from the difference, marking the interval Incomplete.
			f.AssertDestAt("6:00", 10, TimeValueFlags.Incomplete | TimeValueFlags.Provisional);
		});
		f.Step(4, "6:45", 30, _ =>
		{
			f.AssertDestAt("6:00", 20, TimeValueFlags.Incomplete | TimeValueFlags.Provisional);
		});

		f.AssertAllStepsPassed();
	}

	/// <summary>
	/// With NegateDifferences, a falling counter produces positive differences.
	/// </summary>
	[TestMethod]
	public void NegateDifferences()
	{
		using var f = new SeriesFixture();
		using var aggregator = new DifferenceAggregator(f.Source, f.Dest) { NegateDifferences = true };
		aggregator.Initialize();

		f.Step(1, "6:00", 100, _ =>
		{
			f.AssertDestEmptyAt("6:00");
		});
		f.Step(2, "6:15", 90, _ =>
		{
			f.AssertDestAt("6:00", 10, TimeValueFlags.Provisional);
		});
		f.Step(3, "6:30", 70, _ =>
		{
			f.AssertDestAt("6:00", 30, TimeValueFlags.Provisional);
		});

		f.AssertAllStepsPassed();
	}

	/// <summary>
	/// A record older than the destination's length window is ignored: after two in-window records
	/// establish a non-zero difference, adding a record from before the window leaves state
	/// unchanged.
	/// </summary>
	[TestMethod]
	public void IgnoreRecordOlderThanLength()
	{
		using var f = new SeriesFixture();
		using var aggregator = new DifferenceAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.AddSourceRecord("10:15", 100);
		f.AddSourceRecord("10:30", 105);
		Assert.AreEqual(f.At("10:00"), aggregator.IntervalStart);
		f.AssertDestAt("10:00", 5, TimeValueFlags.Provisional);

		f.AddSourceRecord("-2.04:00", 999);

		Assert.AreEqual(f.At("10:00"), aggregator.IntervalStart);
		f.AssertDestAt("10:00", 5, TimeValueFlags.Provisional);
	}

	/// <summary>
	/// An out-of-order record earlier than all existing data must rewind IntervalStart to the
	/// earlier record's interval, which then becomes the new baseline for the recomputed last
	/// interval. Record times sit a few minutes into each hour, off the interval boundary, matching
	/// the forward-filling aggregators' setup.
	/// </summary>
	[TestMethod]
	public void UpdatePastIntervalsWhenOutOfOrderEarlierTime()
	{
		// Arrange
		using var f = new SeriesFixture();
		using var aggregator = new DifferenceAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.AddSourceRecord("10:15", 100);
		f.AddSourceRecord("10:30", 105);
		// Just some pre-act assertions to verify the test setup
		Assert.AreEqual(f.At("10:00"), aggregator.IntervalStart);
		f.AssertDestAt("10:00", 5, TimeValueFlags.Provisional);

		// Act
		f.AddSourceRecord("5:15", 50);

		// Assert
		Assert.AreEqual(f.At("5:00"), aggregator.IntervalStart);
		// 5:00 stays empty: only one record at 5:15, can't compute a diff from one value.
		// 6:00 to 9:00 stay empty: Difference does not forward-fill.
		f.AssertDestEmptyAt("5:00");
		f.AssertDestEmptyAt("6:00");
		f.AssertDestEmptyAt("7:00");
		f.AssertDestEmptyAt("8:00");
		f.AssertDestEmptyAt("9:00");
		// 10:00 is recomputed: a Difference interval's start value is the last source record from
		// before the interval (or the first in-interval record if no earlier one exists). The
		// rewind made (5:15, 50) the new "last before 10:00", so 10:00's diff becomes
		// (10:30 value 105) - 50 = 55, not the original 105 - 100 = 5.
		f.AssertDestAt("10:00", 55, TimeValueFlags.Provisional);
	}

	/// <summary>
	/// Checks that deleting a record that leaves an interval with a single record removes the
	/// interval's result, and the remaining record becomes the next interval's baseline.
	/// </summary>
	[TestMethod]
	public void DeleteResultWhenIntervalLosesItsDifference()
	{
		using var f = new SeriesFixture();
		using var aggregator = new DifferenceAggregator(f.Source, f.Dest);
		aggregator.Initialize();
		f.AddSourceRecord("6:15", 100);
		f.AddSourceRecord("6:30", 110);
		f.AddSourceRecord("7:15", 130);
		f.AssertDestAt("6:00", 10);
		f.AssertDestAt("7:00", 20, TimeValueFlags.Provisional);

		f.Source.AddOrUpdate(TimeValue.EmptyFor(f.At("6:30")));

		// A single record yields no difference
		f.AssertDestEmptyAt("6:00");
		// 6:15 is the new baseline of 7:15
		f.AssertDestAt("7:00", 30, TimeValueFlags.Provisional);
	}

	/// <summary>
	/// Aggregating a realistic batch of source data must yield correct per-interval results despite
	/// out-of-order, replaced, and out-of-window records.
	/// </summary>
	[TestMethod]
	public void AggregateExistingData()
	{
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

		using var aggregator = new DifferenceAggregator(f.Source, f.Dest)
		{
			// Counts the destination length back to the start of the test day
			TimeProvider = new FixedTimeProvider(f.At("1.00:00")),
		};

		aggregator.Initialize();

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
		f.AssertDestAt("15:00", 2, TimeValueFlags.Provisional);
	}

	/// <summary>
	/// Checks that a difference between rated records after a missing one in the same interval is
	/// Incomplete but carries no rating.
	/// </summary>
	[TestMethod]
	public void IgnoreRatingAfterMissingRecord()
	{
		using var f = new SeriesFixture();
		using var aggregator = new DifferenceAggregator(f.Source, f.Dest);
		aggregator.Initialize();
		f.AddSourceRecord("6:10", 0, TimeValueFlags.Missing);
		f.AddSourceRecord("6:20", 100, TimeValueFlags.Good);

		f.AddSourceRecord("6:30", 110, TimeValueFlags.Good);

		f.AssertDestAt("6:00", 10, TimeValueFlags.Incomplete | TimeValueFlags.Provisional);
	}
}
