using Unclassified.TimeData.Aggregations;
using static Unclassified.TimeData.UnitTests.TestSupport.TestHelper;

namespace Unclassified.TimeData.UnitTests.Aggregations;

/// <summary>
/// Tests for behavior specific to <see cref="ChangesAggregator"/>.
/// </summary>
[TestClass]
public class ChangesAggregatorShould
{
	/// <summary>
	/// Checks that unrated values give each interval its number of value changes against the
	/// previous record, Provisional until the interval is finished.
	/// </summary>
	[TestMethod]
	public void AggregateUnratedValues()
	{
		using var f = new SeriesFixture(destConfig: SeriesFixture.DefaultHourlyDestConfig());
		using var aggregator = new ChangesAggregator(f.Source, f.Dest);
		aggregator.Initialize();
		f.CaptureDestEvents();

		// The first record has no record before it, so it is not a change: the interval still gets a
		// record with value 0 because it is not empty.
		f.Step(1, "6:00", 20, _ =>
		{
			Assert.AreEqual(f.At("6:00"), aggregator.IntervalStart);
			f.AssertDestAt("6:00", 0, TimeValueFlags.Provisional);
			// Test aggregator's RecordAdded event
			Assert.AreEqual(f.Dest, f.LastEventSender);
			AssertRecordNoTime(new TimeValue(0, TimeValueFlags.Provisional), f.LastAddedRecord);
		});
		f.Step(2, "6:30", 10, _ =>
		{
			f.AssertDestAt("6:00", 1, TimeValueFlags.Provisional);
			// Test aggregator's RecordAdded event
			AssertRecordNoTime(new TimeValue(1, TimeValueFlags.Provisional), f.LastAddedRecord);
		});
		f.Step(3, "6:45", 10, _ =>
		{
			// Same value, not counted
			f.AssertDestAt("6:00", 1, TimeValueFlags.Provisional);
		});
		f.Step(4, "7:00", 40, _ =>
		{
			Assert.AreEqual(f.At("7:00"), aggregator.IntervalStart);
			f.AssertDestAt("6:00", 1);
			// 7:00's first record uses the previous interval's last record (6:30, value 10) as the
			// baseline: 40 differs, one change.
			f.AssertDestAt("7:00", 1, TimeValueFlags.Provisional);
		});
		f.Step(5, "7:30", 30, _ =>
		{
			f.AssertDestAt("6:00", 1);   // Unchanged
			// 30 differs from 40: a second change
			f.AssertDestAt("7:00", 2, TimeValueFlags.Provisional);
		});
		f.Step(6, "8:00", 30, _ =>
		{
			Assert.AreEqual(f.At("8:00"), aggregator.IntervalStart);
			f.AssertDestAt("7:00", 2);
			f.AssertDestAt("8:00", 0, TimeValueFlags.Provisional);
		});
		f.Step(7, "8:30", 30, _ =>
		{
			f.AssertDestAt("8:00", 0, TimeValueFlags.Provisional);
		});
		f.Step(8, "9:00", 50, _ =>
		{
			Assert.AreEqual(f.At("9:00"), aggregator.IntervalStart);
			f.AssertDestAt("8:00", 0);
			f.AssertDestAt("9:00", 1, TimeValueFlags.Provisional);
		});

		f.AssertAllStepsPassed();
	}

	/// <summary>
	/// Same scenario as <see cref="AggregateUnratedValues"/>, but the source carries a deviating
	/// min/max range around each main value. Changes compares only the main Value, so the result is
	/// identical; the min/max range is ignored and never passed through.
	/// </summary>
	[TestMethod]
	public void AggregateSourceWithMinMaxValues()
	{
		using var f = new SeriesFixture(
			SeriesFixture.DefaultHourlySourceConfigWithMinMax(),
			SeriesFixture.DefaultHourlyDestConfigWithMinMax());
		using var aggregator = new ChangesAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:00", 20, 15, 25, _ =>
		{
			Assert.AreEqual(f.At("6:00"), aggregator.IntervalStart);
			f.AssertDestAtWithMinMax("6:00", 0, 0, 0, TimeValueFlags.Provisional);
		});
		f.Step(2, "6:30", 10, 5, 15, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 1, 1, 1, TimeValueFlags.Provisional);
		});
		f.Step(3, "7:00", 40, 35, 45, _ =>
		{
			Assert.AreEqual(f.At("7:00"), aggregator.IntervalStart);
			f.AssertDestAtWithMinMax("6:00", 1, 1, 1);
			f.AssertDestAtWithMinMax("7:00", 1, 1, 1, TimeValueFlags.Provisional);
		});
		f.Step(4, "7:30", 30, 25, 35, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 1, 1, 1);   // Unchanged
			f.AssertDestAtWithMinMax("7:00", 2, 2, 2, TimeValueFlags.Provisional);
		});
		f.Step(5, "8:00", 50, 45, 55, _ =>
		{
			Assert.AreEqual(f.At("8:00"), aggregator.IntervalStart);
			f.AssertDestAtWithMinMax("7:00", 2, 2, 2);
			f.AssertDestAtWithMinMax("8:00", 1, 1, 1, TimeValueFlags.Provisional);
		});

		f.AssertAllStepsPassed();
	}

	/// <summary>
	/// Changes ignores rating flags (Good/Warning/Error) entirely (the result is a count, not a
	/// value); the changes are still counted.
	/// </summary>
	[TestMethod]
	public void AggregateRatedValues()
	{
		using var f = new SeriesFixture(destConfig: SeriesFixture.DefaultHourlyDestConfig());
		using var aggregator = new ChangesAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:00", 10, _ =>
		{
			f.AssertDestAt("6:00", 0, TimeValueFlags.Provisional);
		});
		f.Step(2, "6:15", 20, TimeValueFlags.Good, _ =>
		{
			f.AssertDestAt("6:00", 1, TimeValueFlags.Provisional);
		});
		f.Step(3, "6:30", 30, TimeValueFlags.Error, _ =>
		{
			f.AssertDestAt("6:00", 2, TimeValueFlags.Provisional);
		});
		f.Step(4, "6:45", 40, TimeValueFlags.Warning, _ =>
		{
			f.AssertDestAt("6:00", 3, TimeValueFlags.Provisional);
		});
		f.Step(5, "7:00", 50, _ =>
		{
			f.AssertDestAt("6:00", 3);
			f.AssertDestAt("7:00", 1, TimeValueFlags.Provisional);
		});

		f.AssertAllStepsPassed();
	}

	/// <summary>
	/// Unlike Difference, Changes is meaning-changing and ignores every source flag except Missing,
	/// so a source-provided Implausible or Incomplete flag does not pass through to the result.
	/// </summary>
	[TestMethod]
	public void AggregateValuesWithOtherFlags()
	{
		using var f = new SeriesFixture(destConfig: SeriesFixture.DefaultHourlyDestConfig());
		using var aggregator = new ChangesAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:00", 10, _ =>
		{
			f.AssertDestAt("6:00", 0, TimeValueFlags.Provisional);
		});
		f.Step(2, "6:15", 20, TimeValueFlags.Implausible, _ =>
		{
			// Implausible is dropped, only Provisional remains for the unfinished interval
			f.AssertDestAt("6:00", 1, TimeValueFlags.Provisional);
		});
		f.Step(3, "6:30", 30, TimeValueFlags.Incomplete, _ =>
		{
			// A source-provided Incomplete is dropped too (no record was missing)
			f.AssertDestAt("6:00", 2, TimeValueFlags.Provisional);
		});
		f.Step(4, "7:00", 50, _ =>
		{
			f.AssertDestAt("6:00", 2);
			f.AssertDestAt("7:00", 1, TimeValueFlags.Provisional);
		});

		f.AssertAllStepsPassed();
	}

	/// <summary>
	/// Checks that a missing record within an interval is not counted as a change but marks the
	/// interval Incomplete, and leaves the next record without a baseline.
	/// </summary>
	[TestMethod]
	public void AggregateWithMissingRecordInInterval()
	{
		using var f = new SeriesFixture(destConfig: SeriesFixture.DefaultHourlyDestConfig());
		using var aggregator = new ChangesAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:00", 10, _ =>
		{
			f.AssertDestAt("6:00", 0, TimeValueFlags.Provisional);
		});
		f.Step(2, "6:15", 20, _ =>
		{
			f.AssertDestAt("6:00", 1, TimeValueFlags.Provisional);
		});
		// A missing record has no value to compare, so it is not a change but marks the interval
		// Incomplete.
		f.Step(3, "6:40", 999, TimeValueFlags.Missing, _ =>
		{
			f.AssertDestAt("6:00", 1, TimeValueFlags.Incomplete | TimeValueFlags.Provisional);
		});
		f.Step(4, "7:00", 40, _ =>
		{
			f.AssertDestAt("6:00", 1, TimeValueFlags.Incomplete);
			// 7:00's baseline (the last record before it, 6:40) is missing, so its change cannot be
			// determined and is not counted; the interval still writes 0.
			f.AssertDestAt("7:00", 0, TimeValueFlags.Provisional);
		});

		f.AssertAllStepsPassed();
	}

	/// <summary>
	/// An all-missing interval produces a Missing record (value zero); the next interval's first
	/// record cannot compare against the missing baseline and counts no change.
	/// </summary>
	[TestMethod]
	public void MarkIntervalMissingWhenAllRecordsMissing()
	{
		using var f = new SeriesFixture(destConfig: SeriesFixture.DefaultHourlyDestConfig());
		using var aggregator = new ChangesAggregator(f.Source, f.Dest);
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
			// Baseline (6:30) is missing, so 7:00's change cannot be determined (like comparing to
			// null): count is 0, but written
			f.AssertDestAt("7:00", 0, TimeValueFlags.Provisional);
		});
		f.Step(4, "7:30", 20, _ =>
		{
			f.AssertDestAt("7:00", 1, TimeValueFlags.Provisional);
		});

		f.AssertAllStepsPassed();
	}

	/// <summary>
	/// Changes neither carries forward nor fills: skipped intervals stay empty, and a missing last
	/// record also breaks the baseline for the next interval after the gap.
	/// </summary>
	[TestMethod]
	public void NotCarryMissingForwardToFollowingIntervals()
	{
		using var f = new SeriesFixture(destConfig: SeriesFixture.DefaultHourlyDestConfig());
		using var aggregator = new ChangesAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:00", 10, _ =>
		{
			f.AssertDestAt("6:00", 0, TimeValueFlags.Provisional);
		});
		f.Step(2, "6:15", 20, _ =>
		{
			f.AssertDestAt("6:00", 1, TimeValueFlags.Provisional);
		});
		f.Step(3, "6:40", 999, TimeValueFlags.Missing, _ =>
		{
			f.AssertDestAt("6:00", 1, TimeValueFlags.Incomplete | TimeValueFlags.Provisional);
		});
		f.Step(4, "9:00", 30, _ =>
		{
			Assert.AreEqual(f.At("9:00"), aggregator.IntervalStart);
			f.AssertDestAt("6:00", 1, TimeValueFlags.Incomplete);
			f.AssertDestEmptyAt("7:00");
			f.AssertDestEmptyAt("8:00");
			// 9:00's baseline (6:40) is missing, so its change cannot be determined: 0, but written.
			f.AssertDestAt("9:00", 0, TimeValueFlags.Provisional);
		});

		f.AssertAllStepsPassed();
	}

	/// <summary>
	/// The previous interval's last record is the baseline for the first change of the next
	/// interval, even when that interval held only a single record.
	/// </summary>
	[TestMethod]
	public void NotCarryForwardFromPreviousInterval()
	{
		using var f = new SeriesFixture(destConfig: SeriesFixture.DefaultHourlyDestConfig());
		using var aggregator = new ChangesAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:15", 10, _ =>
		{
			f.AssertDestAt("6:00", 0, TimeValueFlags.Provisional);
		});
		f.Step(2, "7:30", 20, _ =>
		{
			Assert.AreEqual(f.At("7:00"), aggregator.IntervalStart);
			f.AssertDestAt("6:00", 0);
			// 7:00's change uses the previous interval's last record (6:15, value 10) as baseline:
			// 20 differs, one change.
			f.AssertDestAt("7:00", 1, TimeValueFlags.Provisional);
		});
		f.Step(3, "8:30", 30, _ =>
		{
			Assert.AreEqual(f.At("8:00"), aggregator.IntervalStart);
			f.AssertDestAt("7:00", 1);
			f.AssertDestAt("8:00", 1, TimeValueFlags.Provisional);
		});

		f.AssertAllStepsPassed();
	}

	/// <summary>
	/// Checks that intervals without records are not filled and stay empty, while the last record
	/// before them stays the baseline for the next change.
	/// </summary>
	[TestMethod]
	public void NotCarryForwardAcrossSkippedIntervals()
	{
		using var f = new SeriesFixture(destConfig: SeriesFixture.DefaultHourlyDestConfig());
		using var aggregator = new ChangesAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:15", 10, _ =>
		{
			f.AssertDestAt("6:00", 0, TimeValueFlags.Provisional);
		});
		f.Step(2, "6:45", 20, _ =>
		{
			f.AssertDestAt("6:00", 1, TimeValueFlags.Provisional);
		});
		f.Step(3, "9:30", 30, _ =>
		{
			Assert.AreEqual(f.At("9:00"), aggregator.IntervalStart);
			f.AssertDestAt("6:00", 1);
			// Skipped intervals stay empty; the baseline (6:45, value 20) still spans the gap, so
			// 9:00's record differs and counts one change.
			f.AssertDestEmptyAt("7:00");
			f.AssertDestEmptyAt("8:00");
			f.AssertDestAt("9:00", 1, TimeValueFlags.Provisional);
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
		using var aggregator = new ChangesAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:20", 10, _ =>
		{
			f.AssertDestAt("6:00", 0, TimeValueFlags.Provisional);
		});
		f.Step(2, "6:40", 40, _ =>
		{
			f.AssertDestAt("6:00", 1, TimeValueFlags.Provisional);
		});
		// 6:10 (value 20) arrives after 6:40 (out of order) and is earlier than the previous
		// records, so the interval restarts and the changes are recomputed over the reordered
		// records: 20 (no baseline) -> 40 (change) -> 20 (change) = 2.
		f.Step(3, "6:10", 20, _ =>
		{
			f.AssertDestAt("6:00", 2, TimeValueFlags.Provisional);
		});
		// Replace the 6:20 record (value 10) with a value equal to its predecessor (20): the change
		// at the 6:10 -> 6:20 boundary disappears, so the count drops from 2 to 1; the old value
		// is erased, not retained.
		f.Step(4, "6:20", 20, _ =>
		{
			f.AssertDestAt("6:00", 1, TimeValueFlags.Provisional);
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
		using var aggregator = new ChangesAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:15", 10, _ =>
		{
			f.AssertDestAt("6:00", 0, TimeValueFlags.Provisional);
		});
		f.Step(2, "6:45", 20, _ =>
		{
			Assert.AreEqual(f.At("6:00"), aggregator.IntervalStart);
			f.AssertDestAt("6:00", 1, TimeValueFlags.Provisional);
		});
		aggregator.FinishInterval(f.At("7:00"));
		f.StepNoAdd(3, _ =>
		{
			Assert.AreEqual(f.At("7:00"), aggregator.IntervalStart);
			// 6:00 is finished (Provisional cleared).
			f.AssertDestAt("6:00", 1);
			// The new interval 7:00 has no records of its own, so no record is produced.
			f.AssertDestEmptyAt("7:00");
		});

		f.AssertAllStepsPassed();
	}

	/// <summary>
	/// Changes writes nothing for intervals without their own records (FillsEmptyIntervals is
	/// false), so when the last source record is far in the past, FinishInterval jumps straight to
	/// the target interval instead of stepping through every empty one. The result is the same
	/// either way: the last interval with data is finalized, the gap stays empty, and the state
	/// advances to the target so a later live record still compares against the pre-gap baseline.
	/// </summary>
	[TestMethod]
	public void FinishIntervalSkipsEmptyGapForAbandonedSource()
	{
		using var f = new SeriesFixture(
			destConfig: SeriesFixture.DefaultHourlyDestConfig(),
			sourceFactory: (dir, prefix, cfg, clock) => new CountingFlexibleTimeSeries(dir, prefix, cfg, clock));
		var spy = (CountingFlexibleTimeSeries)f.Source;
		using var aggregator = new ChangesAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.AddSourceRecord("6:10", 100);
		f.AddSourceRecord("6:40", 120);

		// A per-interval walk would query the source once per skipped interval; the jump only a
		// constant number of times. The gap stays within the destination's one-day length so the 6:00
		// and 23:00 records can coexist.
		spy.ResetCounts();
		aggregator.FinishInterval(f.At("23:00"));

		// The interval with data is finalized: the first record has no baseline, the second differs,
		// so one change is counted. The empty gap up to now stays empty.
		Assert.AreEqual(f.At("23:00"), aggregator.IntervalStart);
		f.AssertDestAt("6:00", 1);
		f.AssertDestEmptyAt("7:00");
		f.AssertDestEmptyAt("15:00");
		f.AssertDestEmptyAt("23:00");
		Assert.IsLessThanOrEqualTo(
			2, spy.GetRangeCallCount,
			$"expected O(1) source range queries for the empty gap, but GetRange was called {spy.GetRangeCallCount} times");

		// The state advanced to the target interval, so a later live record compares against the
		// pre-gap baseline (6:40, value 120): 130 differs, one change.
		f.AddSourceRecord("23:15", 130);
		Assert.AreEqual(f.At("23:00"), aggregator.IntervalStart);
		f.AssertDestAt("23:00", 1, TimeValueFlags.Provisional);
	}

	/// <summary>
	/// A record exactly on the interval start still compares against the previous interval's last
	/// record (the baseline), so a differing value counts as a change.
	/// </summary>
	[TestMethod]
	public void SuppressCarryForwardForRecordAtIntervalStart()
	{
		using var f = new SeriesFixture(destConfig: SeriesFixture.DefaultHourlyDestConfig());
		using var aggregator = new ChangesAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:15", 100, _ =>
		{
			f.AssertDestAt("6:00", 0, TimeValueFlags.Provisional);
		});
		f.Step(2, "6:45", 110, _ =>
		{
			f.AssertDestAt("6:00", 1, TimeValueFlags.Provisional);
		});
		f.Step(3, "7:00", 130, _ =>
		{
			Assert.AreEqual(f.At("7:00"), aggregator.IntervalStart);
			f.AssertDestAt("6:00", 1);
			// 7:00 differs from the previous interval's last record (6:45, value 110): one change.
			f.AssertDestAt("7:00", 1, TimeValueFlags.Provisional);
		});

		f.AssertAllStepsPassed();
	}

	/// <summary>
	/// A record older than the destination's length window is ignored: after two in-window records
	/// establish a change, adding a record from before the window leaves state unchanged.
	/// </summary>
	[TestMethod]
	public void IgnoreRecordOlderThanLength()
	{
		using var f = new SeriesFixture(destConfig: SeriesFixture.DefaultHourlyDestConfig());
		using var aggregator = new ChangesAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.AddSourceRecord("10:15", 100);
		f.AddSourceRecord("10:30", 105);
		Assert.AreEqual(f.At("10:00"), aggregator.IntervalStart);
		f.AssertDestAt("10:00", 1, TimeValueFlags.Provisional);

		f.AddSourceRecord("-2.04:00", 999);

		Assert.AreEqual(f.At("10:00"), aggregator.IntervalStart);
		f.AssertDestAt("10:00", 1, TimeValueFlags.Provisional);
	}

	/// <summary>
	/// An out-of-order record earlier than all existing data must rewind IntervalStart to the
	/// earlier record's interval, which then becomes the new baseline for the recomputed last
	/// interval.
	/// </summary>
	[TestMethod]
	public void UpdatePastIntervalsWhenOutOfOrderEarlierTime()
	{
		// Arrange
		using var f = new SeriesFixture(destConfig: SeriesFixture.DefaultHourlyDestConfig());
		using var aggregator = new ChangesAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.AddSourceRecord("10:15", 100);
		f.AddSourceRecord("10:30", 105);
		// Just some pre-act assertions to verify the test setup
		Assert.AreEqual(f.At("10:00"), aggregator.IntervalStart);
		f.AssertDestAt("10:00", 1, TimeValueFlags.Provisional);

		// Act
		f.AddSourceRecord("5:15", 50);

		// Assert
		Assert.AreEqual(f.At("5:00"), aggregator.IntervalStart);
		// 5:00 has only one record with no baseline before it: zero changes, but written.
		f.AssertDestAt("5:00", 0);
		// 6:00 to 9:00 stay empty: Changes does not forward-fill.
		f.AssertDestEmptyAt("6:00");
		f.AssertDestEmptyAt("7:00");
		f.AssertDestEmptyAt("8:00");
		f.AssertDestEmptyAt("9:00");
		// 10:00 is recomputed: the rewind made (5:15, 50) the new "last before 10:00", so 10:15 now
		// differs from 50 (a change) in addition to 10:30 differing from 10:15, for a total of 2.
		f.AssertDestAt("10:00", 2, TimeValueFlags.Provisional);
	}

	/// <summary>
	/// Checks that deleting the only record of an interval removes the interval's result, and the
	/// next record no longer counts as a change against it.
	/// </summary>
	[TestMethod]
	public void DeleteResultWhenIntervalLosesItsRecords()
	{
		using var f = new SeriesFixture(destConfig: SeriesFixture.DefaultHourlyDestConfig());
		using var aggregator = new ChangesAggregator(f.Source, f.Dest);
		aggregator.Initialize();
		f.AddSourceRecord("6:15", 10);
		f.AddSourceRecord("7:15", 20);
		f.AssertDestAt("6:00", 0);
		f.AssertDestAt("7:00", 1, TimeValueFlags.Provisional);

		f.Source.AddOrUpdate(TimeValue.EmptyFor(f.At("6:15")));

		f.AssertDestEmptyAt("6:00");
		// 7:15 lost its baseline, so it is no change any more
		f.AssertDestAt("7:00", 0, TimeValueFlags.Provisional);
	}

	/// <summary>
	/// Aggregating a realistic batch of source data must yield correct per-interval change counts
	/// despite out-of-order, replaced, and out-of-window records.
	/// </summary>
	[TestMethod]
	public void AggregateExistingData()
	{
		using var f = new SeriesFixture(destConfig: SeriesFixture.DefaultHourlyDestConfig());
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

		using var aggregator = new ChangesAggregator(f.Source, f.Dest)
		{
			// Counts the destination length back to the start of the test day
			TimeProvider = new FixedTimeProvider(f.At("1.00:00")),
		};

		aggregator.Initialize();

		// Changes does NOT forward-fill, so intervals with no source records (3 to 5, 11, 12)
		// remain empty. Every consecutive value in this sequence differs, so each interval's change
		// count equals its record count. 2:00 differs from the record before the destination's
		// length window (value 17), still reachable as a baseline, so it counts as one change.
		f.AssertDestEmptyAt("1:00");
		f.AssertDestAt("2:00", 1);
		f.AssertDestEmptyAt("3:00");
		f.AssertDestEmptyAt("4:00");
		f.AssertDestEmptyAt("5:00");
		f.AssertDestAt("6:00", 2);
		f.AssertDestAt("7:00", 2);
		f.AssertDestAt("8:00", 4);
		f.AssertDestAt("9:00", 2);
		f.AssertDestAt("10:00", 1);
		f.AssertDestEmptyAt("11:00");
		f.AssertDestEmptyAt("12:00");
		f.AssertDestAt("13:00", 1);
		f.AssertDestAt("14:00", 1);
		f.AssertDestAt("15:00", 1, TimeValueFlags.Provisional);
	}
}
