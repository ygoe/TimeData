using System.Globalization;
using Unclassified.TimeData.Aggregations;
using Unclassified.TimeData.Storage;
using static Unclassified.TimeData.UnitTests.TestSupport.TestHelper;

namespace Unclassified.TimeData.UnitTests.Aggregations;

/// <summary>
/// Tests for behavior specific to <see cref="SumAggregator"/>.
/// </summary>
[TestClass]
public class SumAggregatorShould
{
	/// <summary>
	/// Checks that unrated values give each interval its sum, Provisional until the interval is
	/// finished.
	/// </summary>
	[TestMethod]
	public void AggregateUnratedValues()
	{
		using var f = new SeriesFixture();
		using var aggregator = new SumAggregator(f.Source, f.Dest);
		aggregator.Initialize();
		f.CaptureDestEvents();

		f.Step(1, "6:00", 20, _ =>
		{
			Assert.AreEqual(f.At("6:00"), aggregator.IntervalStart);
			f.AssertDestAt("6:00", 20, TimeValueFlags.Provisional);
			// Test aggregator's RecordAdded event
			Assert.AreEqual(f.Dest, f.LastEventSender);
			AssertRecordNoTime(new TimeValue(20, TimeValueFlags.Provisional), f.LastAddedRecord);
		});
		f.Step(2, "6:30", 10, _ =>
		{
			f.AssertDestAt("6:00", 30, TimeValueFlags.Provisional);
			// Test aggregator's RecordAdded event
			AssertRecordNoTime(new TimeValue(30, TimeValueFlags.Provisional), f.LastAddedRecord);
		});
		f.Step(3, "7:00", 40, _ =>
		{
			Assert.AreEqual(f.At("7:00"), aggregator.IntervalStart);
			f.AssertDestAt("6:00", 30);
			f.AssertDestAt("7:00", 40, TimeValueFlags.Provisional);
		});
		f.Step(4, "7:30", 30, _ =>
		{
			f.AssertDestAt("6:00", 30);   // Unchanged
			f.AssertDestAt("7:00", 70, TimeValueFlags.Provisional);
		});
		f.Step(5, "8:00", 50, _ =>
		{
			Assert.AreEqual(f.At("8:00"), aggregator.IntervalStart);
			f.AssertDestAt("7:00", 70);
			f.AssertDestAt("8:00", 50, TimeValueFlags.Provisional);
		});

		f.AssertAllStepsPassed();
	}

	/// <summary>
	/// Same scenario as <see cref="AggregateUnratedValues"/>, but the source carries a deviating
	/// min/max range (±5) around each main value. Sum reads only the main Value, so the result is
	/// identical; the min/max range is ignored.
	/// </summary>
	[TestMethod]
	public void AggregateSourceWithMinMaxValues()
	{
		using var f = new SeriesFixture(SeriesFixture.DefaultHourlySourceConfigWithMinMax());
		using var aggregator = new SumAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:00", 20, 15, 25, _ =>
		{
			Assert.AreEqual(f.At("6:00"), aggregator.IntervalStart);
			f.AssertDestAt("6:00", 20, TimeValueFlags.Provisional);
		});
		f.Step(2, "6:30", 10, 5, 15, _ =>
		{
			f.AssertDestAt("6:00", 30, TimeValueFlags.Provisional);
		});
		f.Step(3, "7:00", 40, 35, 45, _ =>
		{
			Assert.AreEqual(f.At("7:00"), aggregator.IntervalStart);
			f.AssertDestAt("6:00", 30);
			f.AssertDestAt("7:00", 40, TimeValueFlags.Provisional);
		});
		f.Step(4, "7:30", 30, 25, 35, _ =>
		{
			f.AssertDestAt("6:00", 30);   // Unchanged
			f.AssertDestAt("7:00", 70, TimeValueFlags.Provisional);
		});
		f.Step(5, "8:00", 50, 45, 55, _ =>
		{
			Assert.AreEqual(f.At("8:00"), aggregator.IntervalStart);
			f.AssertDestAt("7:00", 70);
			f.AssertDestAt("8:00", 50, TimeValueFlags.Provisional);
		});

		f.AssertAllStepsPassed();
	}

	/// <summary>
	/// Sum ignores rating flags (Good/Warning/Error): the values are still summed, but the result
	/// carries no rating.
	/// </summary>
	[TestMethod]
	public void AggregateRatedValues()
	{
		using var f = new SeriesFixture();
		using var aggregator = new SumAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:00", 10, _ =>
		{
			f.AssertDestAt("6:00", 10, TimeValueFlags.Provisional);
		});
		f.Step(2, "6:15", 10, TimeValueFlags.Good, _ =>
		{
			f.AssertDestAt("6:00", 20, TimeValueFlags.Provisional);
		});
		f.Step(3, "6:30", 10, TimeValueFlags.Error, _ =>
		{
			f.AssertDestAt("6:00", 30, TimeValueFlags.Provisional);
		});
		f.Step(4, "6:45", 10, TimeValueFlags.Warning, _ =>
		{
			f.AssertDestAt("6:00", 40, TimeValueFlags.Provisional);
		});
		f.Step(5, "7:00", 10, _ =>
		{
			f.AssertDestAt("6:00", 40);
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
		using var aggregator = new SumAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:00", 10, _ =>
		{
			f.AssertDestAt("6:00", 10, TimeValueFlags.Provisional);
		});
		f.Step(2, "6:15", 10, TimeValueFlags.Implausible, _ =>
		{
			f.AssertDestAt("6:00", 20, TimeValueFlags.Implausible | TimeValueFlags.Provisional);
		});
		f.Step(3, "6:30", 10, TimeValueFlags.Incomplete, _ =>
		{
			f.AssertDestAt("6:00", 30, TimeValueFlags.Implausible | TimeValueFlags.Incomplete | TimeValueFlags.Provisional);
		});
		f.Step(4, "7:00", 10, _ =>
		{
			f.AssertDestAt("6:00", 30, TimeValueFlags.Implausible | TimeValueFlags.Incomplete);
			f.AssertDestAt("7:00", 10, TimeValueFlags.Provisional);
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
		using var f = new SeriesFixture();
		using var aggregator = new SumAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:00", 10, _ =>
		{
			f.AssertDestAt("6:00", 10, TimeValueFlags.Provisional);
		});
		// Values of Missing records are ignored completely, but they mark the interval Incomplete
		f.Step(2, "6:30", 999, TimeValueFlags.Missing, _ =>
		{
			f.AssertDestAt("6:00", 10, TimeValueFlags.Incomplete | TimeValueFlags.Provisional);
		});
		f.Step(3, "6:45", 10, _ =>
		{
			f.AssertDestAt("6:00", 20, TimeValueFlags.Incomplete | TimeValueFlags.Provisional);
		});
		f.Step(4, "7:00", 10, _ =>
		{
			f.AssertDestAt("6:00", 20, TimeValueFlags.Incomplete);
		});

		f.AssertAllStepsPassed();
	}

	/// <summary>
	/// Checks that an interval with only missing records is marked Missing.
	/// </summary>
	[TestMethod]
	public void MarkIntervalMissingWhenAllRecordsMissing()
	{
		using var f = new SeriesFixture();
		using var aggregator = new SumAggregator(f.Source, f.Dest);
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
			f.AssertDestAt("7:00", 10, TimeValueFlags.Provisional);
		});

		f.AssertAllStepsPassed();
	}

	/// <summary>
	/// Sum neither carries forward nor fills: the empty intervals after a missing record stay
	/// empty; only the missing record's own interval is affected.
	/// </summary>
	[TestMethod]
	public void NotCarryMissingForwardToFollowingIntervals()
	{
		using var f = new SeriesFixture();
		using var aggregator = new SumAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:00", 10, _ =>
		{
			f.AssertDestAt("6:00", 10, TimeValueFlags.Provisional);
		});
		f.Step(2, "6:30", 0, TimeValueFlags.Missing, _ =>
		{
			f.AssertDestAt("6:00", 10, TimeValueFlags.Incomplete | TimeValueFlags.Provisional);
		});
		f.Step(3, "9:00", 20, _ =>
		{
			Assert.AreEqual(f.At("9:00"), aggregator.IntervalStart);
			f.AssertDestAt("6:00", 10, TimeValueFlags.Incomplete);
			f.AssertDestEmptyAt("7:00");
			f.AssertDestEmptyAt("8:00");
			f.AssertDestAt("9:00", 20, TimeValueFlags.Provisional);
		});

		f.AssertAllStepsPassed();
	}

	/// <summary>
	/// Sum does not carry forward: each interval sums only its own records.
	/// </summary>
	[TestMethod]
	public void NotCarryForwardFromPreviousInterval()
	{
		using var f = new SeriesFixture();
		using var aggregator = new SumAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:15", 10, _ =>
		{
			f.AssertDestAt("6:00", 10, TimeValueFlags.Provisional);
		});
		f.Step(2, "7:30", 20, _ =>
		{
			Assert.AreEqual(f.At("7:00"), aggregator.IntervalStart);
			f.AssertDestAt("6:00", 10);
			f.AssertDestAt("7:00", 20, TimeValueFlags.Provisional);
		});
		f.Step(3, "8:30", 30, _ =>
		{
			Assert.AreEqual(f.At("8:00"), aggregator.IntervalStart);
			f.AssertDestAt("7:00", 20);
			f.AssertDestAt("8:00", 30, TimeValueFlags.Provisional);
		});

		f.AssertAllStepsPassed();
	}

	/// <summary>
	/// Skipped intervals are not filled; they stay empty.
	/// </summary>
	[TestMethod]
	public void NotCarryForwardAcrossSkippedIntervals()
	{
		using var f = new SeriesFixture();
		using var aggregator = new SumAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:15", 10, _ =>
		{
			f.AssertDestAt("6:00", 10, TimeValueFlags.Provisional);
		});
		f.Step(2, "9:30", 20, _ =>
		{
			Assert.AreEqual(f.At("9:00"), aggregator.IntervalStart);
			f.AssertDestAt("6:00", 10);
			f.AssertDestEmptyAt("7:00");
			f.AssertDestEmptyAt("8:00");
			f.AssertDestAt("9:00", 20, TimeValueFlags.Provisional);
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
		using var aggregator = new SumAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:00", 10, _ =>
		{
			f.AssertDestAt("6:00", 10, TimeValueFlags.Provisional);
		});
		f.Step(2, "6:40", 40, _ =>
		{
			f.AssertDestAt("6:00", 50, TimeValueFlags.Provisional);
		});
		// 6:20 arrives after 6:40 (out of order) but within the same interval: the interval
		// restarts and the sum is recomputed over all three records.
		f.Step(3, "6:20", 20, _ =>
		{
			f.AssertDestAt("6:00", 70, TimeValueFlags.Provisional);
		});
		// Replace the existing 6:00 record (value 10) with a new value: the old value is erased
		// from the sum, not added on top of it (80 + 40 + 20 = 140, not 150).
		f.Step(4, "6:00", 80, _ =>
		{
			f.AssertDestAt("6:00", 140, TimeValueFlags.Provisional);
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
		using var aggregator = new SumAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:15", 10, _ =>
		{
			Assert.AreEqual(f.At("6:00"), aggregator.IntervalStart);
			f.AssertDestAt("6:00", 10, TimeValueFlags.Provisional);
		});
		aggregator.FinishInterval(f.At("7:00"));
		f.StepNoAdd(2, _ =>
		{
			Assert.AreEqual(f.At("7:00"), aggregator.IntervalStart);
			// 6:00 is finished (Provisional cleared). Sum does not carry forward, so the new empty
			// interval 7:00 produces no record.
			f.AssertDestAt("6:00", 10);
			f.AssertDestEmptyAt("7:00");
		});

		f.AssertAllStepsPassed();
	}

	/// <summary>
	/// Sum writes nothing for intervals without their own records (FillsEmptyIntervals is false),
	/// so when the last source record is far in the past, FinishInterval must jump straight to the
	/// target interval instead of stepping through every empty one. The result is the same either
	/// way: the last interval with data is finalized, the gap stays empty, and the state advances
	/// to the target so later live records still aggregate correctly.
	/// </summary>
	[TestMethod]
	public void FinishIntervalSkipsEmptyGapForAbandonedSource()
	{
		using var f = new SeriesFixture(
			sourceFactory: (dir, prefix, cfg, clock) => new CountingFlexibleTimeSeries(dir, prefix, cfg, clock));
		var spy = (CountingFlexibleTimeSeries)f.Source;
		using var aggregator = new SumAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.AddSourceRecord("6:10", 10);
		f.AddSourceRecord("6:40", 20);

		// Finish many intervals past the last record. The output is identical whether the gap is
		// walked or jumped, so a spy source counts reads: a per-interval walk would query the
		// source once per skipped interval (7:00 to 22:00), the jump only a constant number of
		// times. The gap stays within the destination's one-day length so the 6:00 and 23:00
		// records can coexist.
		spy.ResetCounts();
		aggregator.FinishInterval(f.At("23:00"));

		// The interval with data is finalized; the empty gap up to now stays empty.
		Assert.AreEqual(f.At("23:00"), aggregator.IntervalStart);
		f.AssertDestAt("6:00", 30);
		f.AssertDestEmptyAt("7:00");
		f.AssertDestEmptyAt("15:00");
		f.AssertDestEmptyAt("23:00");
		Assert.IsLessThanOrEqualTo(
			2, spy.GetRangeCallCount,
			$"expected O(1) source range queries for the empty gap, but GetRange was called {spy.GetRangeCallCount} times");

		// The state advanced to the target interval, so a later live record aggregates there.
		f.AddSourceRecord("23:15", 5);
		Assert.AreEqual(f.At("23:00"), aggregator.IntervalStart);
		f.AssertDestAt("23:00", 5, TimeValueFlags.Provisional);
	}

	/// <summary>
	/// Checks that a record older than the destination's length is ignored and leaves the current
	/// interval unchanged.
	/// </summary>
	[TestMethod]
	public void IgnoreRecordOlderThanLength()
	{
		using var f = new SeriesFixture();
		using var aggregator = new SumAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.AddSourceRecord("10:15", 5);
		Assert.AreEqual(f.At("10:00"), aggregator.IntervalStart);
		f.AssertDestAt("10:00", 5, TimeValueFlags.Provisional);

		f.AddSourceRecord("-2.04:00", 99);

		Assert.AreEqual(f.At("10:00"), aggregator.IntervalStart);
		f.AssertDestAt("10:00", 5, TimeValueFlags.Provisional);
	}

	/// <summary>
	/// An out-of-order record earlier than all existing data must rewind IntervalStart to the
	/// earlier record's interval; the intermediate intervals stay empty because Sum does not
	/// forward-fill. Record times sit a few minutes into each hour, off the interval boundary,
	/// matching the forward-filling aggregators' setup.
	/// </summary>
	[TestMethod]
	public void UpdatePastIntervalsWhenOutOfOrderEarlierTime()
	{
		// Arrange
		using var f = new SeriesFixture();
		using var aggregator = new SumAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.AddSourceRecord("10:15", 5);
		// Just some pre-act assertions to verify the test setup
		Assert.AreEqual(f.At("10:00"), aggregator.IntervalStart);
		f.AssertDestAt("10:00", 5, TimeValueFlags.Provisional);

		// Act
		f.AddSourceRecord("5:15", 3);

		// Assert
		Assert.AreEqual(f.At("5:00"), aggregator.IntervalStart);
		f.AssertDestAt("5:00", 3);
		f.AssertDestEmptyAt("6:00");
		f.AssertDestEmptyAt("7:00");
		f.AssertDestEmptyAt("8:00");
		f.AssertDestEmptyAt("9:00");
		// Sum does not forward-fill or recompute following intervals, so the earlier record never
		// touches 10:00: it stays exactly as established in step 1 (value 5, Provisional). Adding a
		// value for an earlier interval must not finish a still-open last interval.
		f.AssertDestAt("10:00", 5, TimeValueFlags.Provisional);
	}

	/// <summary>
	/// Checks that deleting the only record of an interval removes the interval's result.
	/// </summary>
	[TestMethod]
	public void DeleteResultWhenIntervalLosesItsRecords()
	{
		using var f = new SeriesFixture();
		using var aggregator = new SumAggregator(f.Source, f.Dest);
		aggregator.Initialize();
		f.AddSourceRecord("6:15", 10);
		f.AddSourceRecord("7:15", 20);
		f.AssertDestAt("6:00", 10);

		f.Source.AddOrUpdate(TimeValue.EmptyFor(f.At("6:15")));

		f.AssertDestEmptyAt("6:00");
		f.AssertDestAt("7:00", 20, TimeValueFlags.Provisional);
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

		using var aggregator = new SumAggregator(f.Source, f.Dest)
		{
			// Counts the destination length back to the start of the test day
			TimeProvider = new FixedTimeProvider(f.At("1.00:00")),
		};

		aggregator.Initialize();

		// SumAggregator does NOT forward-fill, so intervals with no source records (3 to 5, 11, 12)
		// remain empty. Values reflect the actual sums per interval after the Initialize replay.
		// When a record is replaced for a time, only the new value will be counted, the replaced old
		// value is forgotten.
		f.AssertDestEmptyAt("1:00");
		f.AssertDestAt("2:00", 18);
		f.AssertDestEmptyAt("3:00");
		f.AssertDestEmptyAt("4:00");
		f.AssertDestEmptyAt("5:00");
		f.AssertDestAt("6:00", 3);
		f.AssertDestAt("7:00", 7);
		f.AssertDestAt("8:00", 32);
		f.AssertDestAt("9:00", 23);
		f.AssertDestAt("10:00", 15);
		f.AssertDestEmptyAt("11:00");
		f.AssertDestEmptyAt("12:00");
		f.AssertDestAt("13:00", 13);
		f.AssertDestAt("14:00", 14);
		f.AssertDestAt("15:00", 16, TimeValueFlags.Provisional);
	}

	/// <summary>
	/// Checks that a daily sum in local time covers the 23 or 25 hours of a day with a daylight
	/// saving change.
	/// </summary>
	[TestMethod]
	// The spring change day has 23 hours
	[DataRow("2024-03-29T23:00", 72, "2024-03-30", 24, 23, 24)]
	// The autumn change day has 25 hours
	[DataRow("2024-10-25T22:00", 74, "2024-10-26", 24, 25, 24)]
	public void SumLocalDaysAcrossDaylightSavingChange(
		string firstRecordUtc,
		int recordCount,
		string firstDay,
		int expectedSum1,
		int expectedSum2,
		int expectedSum3)
	{
		var destConfig = new TimeSeriesConfig
		{
			StorageType = TimeSeriesStorageType.Float64,
			Interval = Duration.Parse("P1D"),
			Length = Duration.Parse("P10D"),
			TimeZone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin")
		};
		using var f = new SeriesFixture(destConfig: destConfig);
		using var aggregator = new SumAggregator(f.Source, f.Dest);
		aggregator.Initialize();
		var firstRecordTime = DateTime.SpecifyKind(
			DateTime.Parse(firstRecordUtc, CultureInfo.InvariantCulture),
			DateTimeKind.Utc);
		var day = DateTime.Parse(firstDay, CultureInfo.InvariantCulture);

		// One record per UTC hour from the start of the first local day to the start of the fourth
		for (int i = 0; i < recordCount; i++)
		{
			f.Source.AddOrUpdate(new TimeValue(firstRecordTime.AddHours(i), 1));
		}

		Assert.AreEqual(expectedSum1, f.Dest.Get(day).Value);
		Assert.AreEqual(expectedSum2, f.Dest.Get(day.AddDays(1)).Value);
		Assert.AreEqual(expectedSum3, f.Dest.Get(day.AddDays(2)).Value);
	}

	/// <summary>
	/// Checks that a local day whose midnight is skipped by a daylight saving change starts at 01:00
	/// and sums its 23 hours.
	/// </summary>
	[TestMethod]
	public void SumLocalDayStartingAfterMissingMidnight()
	{
		var destConfig = new TimeSeriesConfig
		{
			StorageType = TimeSeriesStorageType.Float64,
			Interval = Duration.Parse("P1D"),
			Length = Duration.Parse("P10D"),
			TimeZone = TestTimeZones.MidnightDaylightSaving
		};
		using var f = new SeriesFixture(destConfig: destConfig);
		using var aggregator = new SumAggregator(f.Source, f.Dest);
		aggregator.Initialize();
		var firstRecordTime = new DateTime(2024, 3, 30, 0, 0, 0, DateTimeKind.Utc);

		// One record per UTC hour from 2024-03-30 to the start of 2024-04-01 local, 23:00 UTC
		for (int i = 0; i <= 47; i++)
		{
			f.Source.AddOrUpdate(new TimeValue(firstRecordTime.AddHours(i), 1));
		}

		// 2024-03-31 starts at 01:00 local, so it has 23 hours
		Assert.AreEqual(24, f.Dest.Get(new DateTime(2024, 3, 30)).Value);
		Assert.AreEqual(23, f.Dest.Get(new DateTime(2024, 3, 31)).Value);
	}

	/// <summary>
	/// Checks that a rated record after a missing one in the same interval gives a result that is
	/// Incomplete but carries no rating.
	/// </summary>
	[TestMethod]
	public void IgnoreRatingAfterMissingRecord()
	{
		using var f = new SeriesFixture();
		using var aggregator = new SumAggregator(f.Source, f.Dest);
		aggregator.Initialize();
		f.AddSourceRecord("6:00", 0, TimeValueFlags.Missing);
		f.AssertDestMissingAt("6:00");

		f.AddSourceRecord("6:30", 10, TimeValueFlags.Good);

		f.AssertDestAt("6:00", 10, TimeValueFlags.Incomplete | TimeValueFlags.Provisional);
	}
}
