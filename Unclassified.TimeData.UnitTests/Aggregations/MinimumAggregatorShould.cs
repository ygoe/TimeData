using Unclassified.TimeData.Aggregations;
using Unclassified.TimeData.Storage;
using static Unclassified.TimeData.UnitTests.TestSupport.TestHelper;

namespace Unclassified.TimeData.UnitTests.Aggregations;

/// <summary>
/// Tests for behavior specific to <see cref="MinimumAggregator"/>.
/// </summary>
[TestClass]
public class MinimumAggregatorShould
{
	/// <summary>
	/// Checks that unrated values give each interval its minimum, Provisional until the interval is
	/// finished.
	/// </summary>
	[TestMethod]
	public void AggregateUnratedValues()
	{
		using var f = new SeriesFixture();
		using var aggregator = new MinimumAggregator(f.Source, f.Dest);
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
			f.AssertDestAt("6:00", 10, TimeValueFlags.Provisional);
			// Test aggregator's RecordAdded event
			AssertRecordNoTime(new TimeValue(10, TimeValueFlags.Provisional), f.LastAddedRecord);
		});
		f.Step(3, "7:00", 40, _ =>
		{
			Assert.AreEqual(f.At("7:00"), aggregator.IntervalStart);
			f.AssertDestAt("6:00", 10);
			f.AssertDestAt("7:00", 40, TimeValueFlags.Provisional);
		});
		f.Step(4, "7:15", 30, _ =>
		{
			f.AssertDestAt("6:00", 10);   // Unchanged
			f.AssertDestAt("7:00", 30, TimeValueFlags.Provisional);
		});
		f.Step(5, "7:30", 30, _ =>
		{
			f.AssertDestAt("7:00", 30, TimeValueFlags.Provisional);
		});
		f.Step(6, "7:45", 50, _ =>
		{
			f.AssertDestAt("7:00", 30, TimeValueFlags.Provisional);
		});
		f.Step(7, "8:00", 60, _ =>
		{
			Assert.AreEqual(f.At("8:00"), aggregator.IntervalStart);
			f.AssertDestAt("7:00", 30);
			f.AssertDestAt("8:00", 60, TimeValueFlags.Provisional);
		});

		f.AssertAllStepsPassed();
	}

	/// <summary>
	/// Same scenario as <see cref="AggregateUnratedValues"/>, but the source carries a deviating
	/// min/max range (±5) around each main value. The aggregator folds each record into the running
	/// minimum using its MinValue, so every interval result is lowered by 5; using Value or
	/// MaxValue would yield a higher number.
	/// </summary>
	[TestMethod]
	public void AggregateSourceWithMinMaxValues()
	{
		using var f = new SeriesFixture(
			SeriesFixture.DefaultHourlySourceConfigWithMinMax(),
			SeriesFixture.DefaultHourlyDestConfigWithMinMax());
		using var aggregator = new MinimumAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:00", 20, 15, 25, _ =>
		{
			Assert.AreEqual(f.At("6:00"), aggregator.IntervalStart);
			f.AssertDestAtWithMinMax("6:00", 15, 15, 15, TimeValueFlags.Provisional);
		});
		f.Step(2, "6:30", 10, 5, 15, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 5, 5, 5, TimeValueFlags.Provisional);
		});
		f.Step(3, "7:00", 40, 35, 45, _ =>
		{
			Assert.AreEqual(f.At("7:00"), aggregator.IntervalStart);
			f.AssertDestAtWithMinMax("6:00", 5, 5, 5);
			f.AssertDestAtWithMinMax("7:00", 35, 35, 35, TimeValueFlags.Provisional);
		});
		f.Step(4, "7:15", 30, 25, 35, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 5, 5, 5);   // Unchanged
			f.AssertDestAtWithMinMax("7:00", 25, 25, 25, TimeValueFlags.Provisional);
		});
		f.Step(5, "7:30", 30, 25, 35, _ =>
		{
			f.AssertDestAtWithMinMax("7:00", 25, 25, 25, TimeValueFlags.Provisional);
		});
		f.Step(6, "7:45", 50, 45, 55, _ =>
		{
			f.AssertDestAtWithMinMax("7:00", 25, 25, 25, TimeValueFlags.Provisional);
		});
		f.Step(7, "8:00", 60, 55, 65, _ =>
		{
			Assert.AreEqual(f.At("8:00"), aggregator.IntervalStart);
			f.AssertDestAtWithMinMax("7:00", 25, 25, 25);
			f.AssertDestAtWithMinMax("8:00", 55, 55, 55, TimeValueFlags.Provisional);
		});

		f.AssertAllStepsPassed();
	}

	/// <summary>
	/// Constant value 10 keeps the minimum trivial so the test is purely about rating propagation.
	/// </summary>
	[TestMethod]
	public void AggregateRatedValues()
	{
		using var f = new SeriesFixture();
		using var aggregator = new MinimumAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:00", 10, _ =>
		{
			f.AssertDestAt("6:00", 10, TimeValueFlags.Provisional);
		});
		f.Step(2, "6:15", 10, TimeValueFlags.Good, _ =>
		{
			f.AssertDestAt("6:00", 10, TimeValueFlags.Good | TimeValueFlags.Provisional);
		});
		f.Step(3, "6:30", 10, TimeValueFlags.Error, _ =>
		{
			f.AssertDestAt("6:00", 10, TimeValueFlags.Error | TimeValueFlags.Provisional);
		});
		f.Step(4, "6:45", 10, TimeValueFlags.Warning, _ =>
		{
			f.AssertDestAt("6:00", 10, TimeValueFlags.Error | TimeValueFlags.Provisional);
		});
		f.Step(5, "7:15", 10, _ =>
		{
			f.AssertDestAt("6:00", 10, TimeValueFlags.Error);
			f.AssertDestAt("7:00", 10, TimeValueFlags.Warning | TimeValueFlags.Provisional);
		});
		f.Step(6, "8:00", 10, _ =>
		{
			f.AssertDestAt("7:00", 10, TimeValueFlags.Warning);
			f.AssertDestAt("8:00", 10, TimeValueFlags.Provisional);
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
		using var f = new SeriesFixture();
		using var aggregator = new MinimumAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:00", 10, _ =>
		{
			f.AssertDestAt("6:00", 10, TimeValueFlags.Provisional);
		});
		f.Step(2, "6:15", 10, TimeValueFlags.Implausible, _ =>
		{
			f.AssertDestAt("6:00", 10, TimeValueFlags.Implausible | TimeValueFlags.Provisional);
		});
		f.Step(3, "6:30", 10, TimeValueFlags.Incomplete, _ =>
		{
			f.AssertDestAt("6:00", 10, TimeValueFlags.Implausible | TimeValueFlags.Incomplete | TimeValueFlags.Provisional);
		});
		f.Step(4, "7:00", 10, _ =>
		{
			f.AssertDestAt("6:00", 10, TimeValueFlags.Implausible | TimeValueFlags.Incomplete);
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
		using var aggregator = new MinimumAggregator(f.Source, f.Dest);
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
			f.AssertDestAt("6:00", 10, TimeValueFlags.Incomplete | TimeValueFlags.Provisional);
		});
		f.Step(4, "7:00", 10, _ =>
		{
			f.AssertDestAt("6:00", 10, TimeValueFlags.Incomplete);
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
		using var aggregator = new MinimumAggregator(f.Source, f.Dest);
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
	/// Checks that a missing last record of an interval marks the following intervals without
	/// records Missing.
	/// </summary>
	[TestMethod]
	public void CarryMissingForwardToFollowingIntervals()
	{
		using var f = new SeriesFixture();
		using var aggregator = new MinimumAggregator(f.Source, f.Dest);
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
			f.AssertDestMissingAt("7:00");
			f.AssertDestMissingAt("8:00");
			f.AssertDestAt("9:00", 20, TimeValueFlags.Provisional);
		});

		f.AssertAllStepsPassed();
	}

	/// <summary>
	/// Checks that the previous interval's last value is carried into the next interval and counts
	/// towards its minimum until the interval's first record.
	/// </summary>
	[TestMethod]
	public void CarryForwardFromPreviousInterval()
	{
		using var f = new SeriesFixture();
		using var aggregator = new MinimumAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:15", 10, _ =>
		{
			f.AssertDestAt("6:00", 10, TimeValueFlags.Provisional);
		});
		f.Step(2, "7:30", 20, _ =>
		{
			Assert.AreEqual(f.At("7:00"), aggregator.IntervalStart);
			f.AssertDestAt("6:00", 10);
			// 7:00 minimum is the carried-forward 10 (valid until 7:30), below the in-interval 20.
			f.AssertDestAt("7:00", 10, TimeValueFlags.Provisional);
		});
		f.Step(3, "8:30", 30, _ =>
		{
			Assert.AreEqual(f.At("8:00"), aggregator.IntervalStart);
			f.AssertDestAt("7:00", 10);
			f.AssertDestAt("8:00", 20, TimeValueFlags.Provisional);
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
		using var f = new SeriesFixture();
		using var aggregator = new MinimumAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:15", 10, _ =>
		{
			f.AssertDestAt("6:00", 10, TimeValueFlags.Provisional);
		});
		f.Step(2, "9:30", 20, _ =>
		{
			Assert.AreEqual(f.At("9:00"), aggregator.IntervalStart);
			f.AssertDestAt("6:00", 10);
			f.AssertDestAt("7:00", 10);
			f.AssertDestAt("8:00", 10);
			f.AssertDestAt("9:00", 10, TimeValueFlags.Provisional);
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
		using var f = new SeriesFixture();
		using var aggregator = new MinimumAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:15", 10, TimeValueFlags.Warning, _ =>
		{
			f.AssertDestAt("6:00", 10, TimeValueFlags.Warning | TimeValueFlags.Provisional);
		});
		f.Step(2, "8:30", 20, _ =>
		{
			f.AssertDestAt("6:00", 10, TimeValueFlags.Warning);
			f.AssertDestAt("7:00", 10, TimeValueFlags.Warning);
			f.AssertDestAt("8:00", 10, TimeValueFlags.Warning | TimeValueFlags.Provisional);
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
		using var aggregator = new MinimumAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:00", 40, _ =>
		{
			f.AssertDestAt("6:00", 40, TimeValueFlags.Provisional);
		});
		f.Step(2, "6:40", 30, _ =>
		{
			f.AssertDestAt("6:00", 30, TimeValueFlags.Provisional);
		});
		// 6:20 (value 10) arrives after 6:40 (out of order) but within the same interval: the
		// interval restarts and the minimum drops to the new lowest value.
		f.Step(3, "6:20", 10, _ =>
		{
			f.AssertDestAt("6:00", 10, TimeValueFlags.Provisional);
		});
		// Replace the 6:20 record that currently holds the minimum (value 10) with a higher value:
		// the old minimum must be erased so the result rises to the next lowest value (30), rather
		// than sticking at the replaced 10.
		f.Step(4, "6:20", 50, _ =>
		{
			f.AssertDestAt("6:00", 30, TimeValueFlags.Provisional);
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
		using var aggregator = new MinimumAggregator(f.Source, f.Dest);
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
			// 6:00 is finished (Provisional cleared)
			f.AssertDestAt("6:00", 10);
			f.AssertDestEmptyAt("7:00");
		});

		f.AssertAllStepsPassed();
	}

	/// <summary>
	/// Minimum carries the last value forward (FillsEmptyIntervals is true), so FinishInterval over
	/// an abandoned source fills every interval in the gap with that carried-forward value rather
	/// than leaving them empty, and advances the state to the target interval.
	/// </summary>
	[TestMethod]
	public void FinishIntervalFillsEmptyGapForAbandonedSource()
	{
		using var f = new SeriesFixture();
		using var aggregator = new MinimumAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.AddSourceRecord("6:00", 10);
		aggregator.FinishInterval(f.At("10:00"));

		// Every interval in the gap is filled with the carried-forward value; the target interval
		// is opened but holds no data of its own yet.
		Assert.AreEqual(f.At("10:00"), aggregator.IntervalStart);
		f.AssertDestAt("6:00", 10);
		f.AssertDestAt("7:00", 10);
		f.AssertDestAt("8:00", 10);
		f.AssertDestAt("9:00", 10);
		f.AssertDestEmptyAt("10:00");
	}

	/// <summary>
	/// Checks that the previous interval's value is not carried into an interval whose first record
	/// lies exactly at its start.
	/// </summary>
	[TestMethod]
	public void SuppressCarryForwardForRecordAtIntervalStart()
	{
		using var f = new SeriesFixture();
		using var aggregator = new MinimumAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:15", 10, _ =>
		{
			f.AssertDestAt("6:00", 10, TimeValueFlags.Provisional);
		});
		// 7:00 lands exactly on the interval start, so 10 is NOT carried forward: 7:00's minimum is
		// the in-interval 20.
		f.Step(2, "7:00", 20, _ =>
		{
			Assert.AreEqual(f.At("7:00"), aggregator.IntervalStart);
			f.AssertDestAt("6:00", 10);
			f.AssertDestAt("7:00", 20, TimeValueFlags.Provisional);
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
		using var f = new SeriesFixture();
		using var aggregator = new MinimumAggregator(f.Source, f.Dest);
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
	/// earlier record's interval and forward-fill the intermediate intervals with its value
	/// (Minimum fills empty intervals from the prior last value). Record times sit a few minutes
	/// into each hour, off the interval boundary, so the carry-forward into the next interval is
	/// exercised.
	/// </summary>
	[TestMethod]
	public void UpdatePastIntervalsWhenOutOfOrderEarlierTime()
	{
		// Arrange
		using var f = new SeriesFixture();
		using var aggregator = new MinimumAggregator(f.Source, f.Dest);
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
		f.AssertDestAt("6:00", 3);
		f.AssertDestAt("7:00", 3);
		f.AssertDestAt("8:00", 3);
		f.AssertDestAt("9:00", 3);
		// 10:00 is recomputed by the rewind: minimum of the carry-forward value 3 and the
		// in-interval value 5 is 3. 10:15 is still the last source record, so the interval stays
		// open and must keep its Provisional flag (adding an earlier record must not finish it).
		f.AssertDestAt("10:00", 3, TimeValueFlags.Provisional);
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

		using var aggregator = new MinimumAggregator(f.Source, f.Dest)
		{
			// Counts the destination length back to the start of the test day
			TimeProvider = new FixedTimeProvider(f.At("1.00:00")),
		};

		aggregator.Initialize();

		f.AssertDestEmptyAt("1:00");
		f.AssertDestAt("2:00", 18);
		f.AssertDestAt("3:00", 18);
		f.AssertDestAt("4:00", 18);
		f.AssertDestAt("5:00", 18);
		f.AssertDestAt("6:00", 1);
		f.AssertDestAt("7:00", 3);
		f.AssertDestAt("8:00", 5);
		f.AssertDestAt("9:00", 10);
		f.AssertDestAt("10:00", 12);
		f.AssertDestAt("11:00", 15);
		f.AssertDestAt("12:00", 15);
		f.AssertDestAt("13:00", 13);
		f.AssertDestAt("14:00", 14);
		f.AssertDestAt("15:00", 14, TimeValueFlags.Provisional);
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

		using var aggregator1 = new MinimumAggregator(sourceSeries, dest1Series);
		using var aggregator2 = new MinimumAggregator(dest1Series, dest2Series);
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
		AssertAggregatedFromInputs(sourceSeries, dest1Series, TimeSpan.FromMinutes(1), r => r.Min(x => x.Value));
		AssertAggregatedFromInputs(dest1Series, dest2Series, TimeSpan.FromMinutes(5), r => r.Min(x => x.Value));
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

		using var aggregator1 = new MinimumAggregator(sourceSeries, dest1Series);
		using var aggregator2 = new MinimumAggregator(dest1Series, dest2Series);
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
		using var aggregator = new MinimumAggregator(f.Source, f.Dest);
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
		using var aggregator = new MinimumAggregator(f.Source, f.Dest);
		aggregator.Initialize();
		f.AddSourceRecord("6:15", 10);
		f.AddSourceRecord("7:15", 20);
		f.AddSourceRecord("9:15", 30);
		f.AddSourceRecord("10:15", 40);

		f.Source.AddOrUpdate(TimeValue.EmptyFor(f.At("7:15")));

		f.AssertDestAt("7:00", 10);
		f.AssertDestAt("8:00", 10);
		f.AssertDestAt("9:00", 10);
	}

	/// <summary>
	/// Checks that a late correction of the previous interval's last record to Missing marks the
	/// following interval Missing when it has no valid value of its own.
	/// </summary>
	[TestMethod]
	public void MarkFollowingIntervalMissingOnLateCorrection()
	{
		using var f = new SeriesFixture();
		using var aggregator = new MinimumAggregator(f.Source, f.Dest);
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
		using var aggregator = new MinimumAggregator(f.Source, f.Dest);
		aggregator.Initialize();
		f.AddSourceRecord("6:15", 10, TimeValueFlags.Error);
		f.AddSourceRecord("7:15", 0, TimeValueFlags.Missing);
		f.AddSourceRecord("7:30", 20);
		f.AddSourceRecord("8:10", 30);

		f.AddSourceRecord("6:15", 11, TimeValueFlags.Error);

		f.AssertDestAt("7:00", 11, TimeValueFlags.Error | TimeValueFlags.Incomplete);
	}

	/// <summary>
	/// Checks that a late correction of a source record's min/max range is carried forward into the
	/// following intervals.
	/// </summary>
	[TestMethod]
	public void CarrySourceRangeOnLateCorrection()
	{
		using var f = new SeriesFixture(sourceConfig: SeriesFixture.DefaultHourlySourceConfigWithMinMax());
		using var aggregator = new MinimumAggregator(f.Source, f.Dest);
		aggregator.Initialize();
		f.Source.AddOrUpdate(new TimeValue(f.At("6:15"), 10, 5, 15));
		f.AddSourceRecord("9:30", 20);

		f.Source.AddOrUpdate(new TimeValue(f.At("6:15"), 10, 4, 16));

		f.AssertDestAt("7:00", 4);
		f.AssertDestAt("8:00", 4);
	}
}
