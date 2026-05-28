using Unclassified.TimeData.Aggregations;
using Unclassified.TimeData.Storage;
using static Unclassified.TimeData.UnitTests.TestHelper;

namespace Unclassified.TimeData.UnitTests;

[TestClass]
public class MinimumAggregatorShould
{
	private static TimeValue[] BuildCanonicalRecords(SeriesFixture f) =>
	[
		new TimeValue(f.At(0,  6,  0),  2),   // 0
		new TimeValue(f.At(0,  6,  6),  1),   // 1
		new TimeValue(f.At(0,  7,  0),  3),   // 2
		new TimeValue(f.At(0,  7, 30),  4),   // 3
		new TimeValue(f.At(0,  8,  0),  5),   // 4
		new TimeValue(f.At(0,  8, 15),  6),   // 5
		new TimeValue(f.At(0,  8, 30),  7),   // 6
		new TimeValue(f.At(0,  8, 30),  8),   // 7
		new TimeValue(f.At(0,  8, 15),  9),   // 8
		new TimeValue(f.At(0,  8, 45), 10),   // 9
		new TimeValue(f.At(0,  9, 15), 11),   // 10
		new TimeValue(f.At(0,  9, 30), 12),   // 11
		new TimeValue(f.At(0, 13, 30), 13),   // 12
		new TimeValue(f.At(0, 14,  0), 14),   // 13
		new TimeValue(f.At(0, 10, 12), 15),   // 14
		new TimeValue(f.At(0, 15, 45), 16),   // 15
	];

	[TestMethod]
	public void Aggregate()
	{
		using var f = new SeriesFixture();
		TimeValue[] records = BuildCanonicalRecords(f);

		using var aggregator = new MinimumAggregator(f.Source, f.Dest);
		aggregator.Initialize();
		f.CaptureDestEvents();

		f.Step(0, records[0], _ =>
		{
			Assert.AreEqual(f.At(0, 6, 0), aggregator.IntervalStart);
			Assert.AreEqual(f.Dest, f.LastEventSender);
			AssertRecordNoTime(new TimeValue(2, TimeValueFlags.Incomplete), f.LastAddedRecord);
			f.AssertDestAt(0, 6, 0, new TimeValue(2, TimeValueFlags.Incomplete));
		});
		f.Step(1, records[1], _ =>
		{
			// MinimumAggregator.Update only "applies" the previous record's value to the running min
			// when the new record arrives — the new record's own value is held back until the next
			// one. So adding (6:06, 1) leaves dest at 6:00 holding 2 (the previous value), not 1.
			Assert.AreEqual(f.At(0, 6, 0), aggregator.IntervalStart);
			AssertRecordNoTime(new TimeValue(2, TimeValueFlags.Incomplete), f.LastAddedRecord);
			f.AssertDestAt(0, 6, 0, new TimeValue(2, TimeValueFlags.Incomplete));
		});
		f.Step(2, records[2], _ =>
		{
			Assert.AreEqual(f.At(0, 7, 0), aggregator.IntervalStart);
			f.AssertDestAt(0, 6, 0, new TimeValue(1));
			f.AssertDestAt(0, 7, 0, new TimeValue(3, TimeValueFlags.Incomplete));
		});
		f.Step(3, records[3], _ =>
		{
			Assert.AreEqual(f.At(0, 7, 0), aggregator.IntervalStart);
			f.AssertDestAt(0, 6, 0, new TimeValue(1));
			f.AssertDestAt(0, 7, 0, new TimeValue(3, TimeValueFlags.Incomplete));
		});
		f.Step(4, records[4], _ =>
		{
			Assert.AreEqual(f.At(0, 8, 0), aggregator.IntervalStart);
			f.AssertDestAt(0, 6, 0, new TimeValue(1));
			f.AssertDestAt(0, 7, 0, new TimeValue(3));
			f.AssertDestAt(0, 8, 0, new TimeValue(5, TimeValueFlags.Incomplete));
		});
		// step 5: no asserts in original test
		f.Step(5, records[5], _ => { });
		f.Step(6, records[6], _ =>
		{
			Assert.AreEqual(f.At(0, 8, 0), aggregator.IntervalStart);
			f.AssertDestAt(0, 8, 0, new TimeValue(5, TimeValueFlags.Incomplete));
		});
		f.Step(7, records[7], _ =>
		{
			Assert.AreEqual(f.At(0, 8, 0), aggregator.IntervalStart);
			f.AssertDestAt(0, 8, 0, new TimeValue(5, TimeValueFlags.Incomplete));
		});
		f.Step(8, records[8], _ =>
		{
			Assert.AreEqual(f.At(0, 8, 0), aggregator.IntervalStart);
			f.AssertDestAt(0, 8, 0, new TimeValue(5, TimeValueFlags.Incomplete));
		});
		f.Step(9, records[9], _ =>
		{
			Assert.AreEqual(f.At(0, 8, 0), aggregator.IntervalStart);
			f.AssertDestAt(0, 8, 0, new TimeValue(5, TimeValueFlags.Incomplete));
		});
		f.Step(10, records[10], _ =>
		{
			// New interval 9:00. Start() seeds state.Min from the previous interval's last record
			// (8:45, value 10), then folds in the new record (9:15, value 11) → min = 10.
			Assert.AreEqual(f.At(0, 9, 0), aggregator.IntervalStart);
			f.AssertDestAt(0, 8, 0, new TimeValue(5));
			f.AssertDestAt(0, 9, 0, new TimeValue(10, TimeValueFlags.Incomplete));
		});
		f.Step(11, records[11], _ =>
		{
			Assert.AreEqual(f.At(0, 9, 0), aggregator.IntervalStart);
			f.AssertDestAt(0, 9, 0, new TimeValue(10, TimeValueFlags.Incomplete));
		});
		f.Step(12, records[12], _ =>
		{
			Assert.AreEqual(f.At(0, 13, 0), aggregator.IntervalStart);
			f.AssertDestAt(0, 9, 0, new TimeValue(10));
			f.AssertDestAt(0, 10, 0, new TimeValue(12));
			f.AssertDestAt(0, 11, 0, new TimeValue(12));
			f.AssertDestAt(0, 12, 0, new TimeValue(12));
			f.AssertDestAt(0, 13, 0, new TimeValue(12, TimeValueFlags.Incomplete));
			f.AssertDestEmptyAt(0, 14, 0);
		});
		f.Step(13, records[13], _ =>
		{
			Assert.AreEqual(f.At(0, 14, 0), aggregator.IntervalStart);
			f.AssertDestAt(0, 12, 0, new TimeValue(12));
			f.AssertDestAt(0, 13, 0, new TimeValue(12));
			f.AssertDestAt(0, 14, 0, new TimeValue(14, TimeValueFlags.Incomplete));
		});
		f.Step(14, records[14], _ =>
		{
			Assert.AreEqual(f.At(0, 10, 0), aggregator.IntervalStart);
			f.AssertDestAt(0, 10, 0, new TimeValue(12));
			f.AssertDestAt(0, 11, 0, new TimeValue(15));
			f.AssertDestAt(0, 12, 0, new TimeValue(15));
			f.AssertDestAt(0, 13, 0, new TimeValue(13));
		});
		f.Step(15, records[15], _ =>
		{
			// New interval 15:00. Start() folds in previous-interval last record (14:00, value 14)
			// and the new record (15:45, value 16). Min over both = 14.
			Assert.AreEqual(f.At(0, 15, 0), aggregator.IntervalStart);
			f.AssertDestAt(0, 13, 0, new TimeValue(13));
			f.AssertDestAt(0, 14, 0, new TimeValue(14));
			f.AssertDestAt(0, 15, 0, new TimeValue(14, TimeValueFlags.Incomplete));
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void Aggregate_RecordOlderThanLength_IsIgnored()
	{
		using var f = new SeriesFixture();
		TimeValue[] records = BuildCanonicalRecords(f);

		using var aggregator = new MinimumAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		foreach (var r in records)
		{
			f.Source.AddOrUpdate(r);
		}

		f.Source.AddOrUpdate(new TimeValue(f.At(-2, 4, 0), 17));

		Assert.AreEqual(f.At(0, 15, 0), aggregator.IntervalStart);
		Assert.IsTrue(f.GetDestAt(0, 1, 0).IsEmpty);
		Assert.IsTrue(f.GetDestAt(0, 5, 0).IsEmpty);
		AssertRecordNoTime(new TimeValue(1), f.GetDestAt(0, 6, 0));
	}

	[TestMethod]
	public void Aggregate_OutOfOrderEarlierTime_UpdatesPastIntervals()
	{
		using var f = new SeriesFixture();
		TimeValue[] records = BuildCanonicalRecords(f);

		using var aggregator = new MinimumAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		foreach (var r in records)
		{
			f.Source.AddOrUpdate(r);
		}
		f.Source.AddOrUpdate(new TimeValue(f.At(-2, 4, 0), 17));
		f.Source.AddOrUpdate(new TimeValue(f.At(0, 2, 0), 18));

		Assert.AreEqual(f.At(0, 2, 0), aggregator.IntervalStart);
		Assert.IsTrue(f.GetDestAt(0, 1, 0).IsEmpty);
		AssertRecordNoTime(new TimeValue(18), f.GetDestAt(0, 2, 0));
		AssertRecordNoTime(new TimeValue(18), f.GetDestAt(0, 3, 0));
		AssertRecordNoTime(new TimeValue(18), f.GetDestAt(0, 4, 0));
		AssertRecordNoTime(new TimeValue(18), f.GetDestAt(0, 5, 0));
		AssertRecordNoTime(new TimeValue(1), f.GetDestAt(0, 6, 0));
	}

	[TestMethod]
	public void AggregateWithMissing()
	{
		using var f = new SeriesFixture();
		TimeValue[] records =
		[
			new TimeValue(f.At(0,  6,  0), 1),                                  // 0
			new TimeValue(f.At(0,  6,  6), 2, TimeValueFlags.Missing),          // 1
			new TimeValue(f.At(0,  6, 30), 3),                                  // 2
			new TimeValue(f.At(0,  7, 30), 4),                                  // 3
			new TimeValue(f.At(0,  8,  0), 5, TimeValueFlags.Missing),          // 4
			new TimeValue(f.At(0,  8, 15), 6),                                  // 5
			new TimeValue(f.At(0,  8, 45), 7, TimeValueFlags.Missing),          // 6
			new TimeValue(f.At(0, 10, 15), 8),                                  // 7
			new TimeValue(f.At(0, 11,  0), 9, TimeValueFlags.Missing),          // 8
			new TimeValue(f.At(0, 13,  0), 10),                                 // 9
		];

		using var aggregator = new MinimumAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(0, records[0], _ =>
		{
			Assert.AreEqual(f.At(0, 6, 0), aggregator.IntervalStart);
			f.AssertDestAt(0, 6, 0, new TimeValue(1, TimeValueFlags.Incomplete));
		});
		f.Step(1, records[1], _ =>
		{
			Assert.AreEqual(f.At(0, 6, 0), aggregator.IntervalStart);
			f.AssertDestAt(0, 6, 0, new TimeValue(1, TimeValueFlags.Incomplete));
		});
		f.Step(2, records[2], _ =>
		{
			Assert.AreEqual(f.At(0, 6, 0), aggregator.IntervalStart);
			f.AssertDestAt(0, 6, 0, new TimeValue(1, TimeValueFlags.Incomplete));
		});
		f.Step(3, records[3], _ =>
		{
			Assert.AreEqual(f.At(0, 7, 0), aggregator.IntervalStart);
			f.AssertDestAt(0, 6, 0, new TimeValue(1, TimeValueFlags.Incomplete));
			f.AssertDestAt(0, 7, 0, new TimeValue(3, TimeValueFlags.Incomplete));
		});
		f.Step(4, records[4], _ =>
		{
			Assert.AreEqual(f.At(0, 8, 0), aggregator.IntervalStart);
			f.AssertDestAt(0, 7, 0, new TimeValue(3));
			f.AssertDestMissingAt(0, 8, 0);
		});
		f.Step(5, records[5], _ =>
		{
			Assert.AreEqual(f.At(0, 8, 0), aggregator.IntervalStart);
			f.AssertDestAt(0, 8, 0, new TimeValue(6, TimeValueFlags.Incomplete));
		});
		f.Step(6, records[6], _ =>
		{
			Assert.AreEqual(f.At(0, 8, 0), aggregator.IntervalStart);
			f.AssertDestAt(0, 8, 0, new TimeValue(6, TimeValueFlags.Incomplete));
		});
		f.Step(7, records[7], _ =>
		{
			Assert.AreEqual(f.At(0, 10, 0), aggregator.IntervalStart);
			f.AssertDestAt(0, 8, 0, new TimeValue(6, TimeValueFlags.Incomplete));
			f.AssertDestMissingAt(0, 9, 0);
			f.AssertDestAt(0, 10, 0, new TimeValue(8, TimeValueFlags.Incomplete));

			// Simulate delay and finish current interval as the next one starts
			aggregator.FinishInterval(f.At(0, 11, 0));

			f.AssertDestAt(0, 11, 0, new TimeValue(8, TimeValueFlags.Incomplete));
		});
		f.Step(8, records[8], _ =>
		{
			Assert.AreEqual(f.At(0, 11, 0), aggregator.IntervalStart);
			f.AssertDestMissingAt(0, 11, 0);
		});
		f.Step(9, records[9], _ =>
		{
			Assert.AreEqual(f.At(0, 13, 0), aggregator.IntervalStart);
			f.AssertDestMissingAt(0, 11, 0);
			f.AssertDestMissingAt(0, 12, 0);
			// NOTE: For an empty interval after a missing record, the empty record would be more
			// suitable, but that's way harder to generate, so we just keep the missing rating
			// forever until some value appears again.
			f.AssertDestAt(0, 13, 0, new TimeValue(10, TimeValueFlags.Incomplete));
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void AggregateWithRatingsAndFlags()
	{
		using var f = new SeriesFixture();
		TimeValue[] records =
		[
			new TimeValue(f.At(0, 6,  0), 1),                                   // 0
			new TimeValue(f.At(0, 6,  6), 1, TimeValueFlags.Good),              // 1
			new TimeValue(f.At(0, 6, 12), 1, TimeValueFlags.Missing),           // 2
			new TimeValue(f.At(0, 6, 30), 1, TimeValueFlags.Error),             // 3
			new TimeValue(f.At(0, 6, 45), 1, TimeValueFlags.Warning),           // 4
			new TimeValue(f.At(0, 7, 10), 1),                                   // 5
			new TimeValue(f.At(0, 7, 20), 1, TimeValueFlags.Incomplete),        // 6
			new TimeValue(f.At(0, 7, 30), 1),                                   // 7
			new TimeValue(f.At(0, 8,  0), 1),                                   // 8
			new TimeValue(f.At(0, 8, 10), 1, TimeValueFlags.Implausible),       // 9
			new TimeValue(f.At(0, 10, 15), 1),                                  // 10
		];

		using var aggregator = new MinimumAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(0, records[0], _ =>
			f.AssertDestAtWithMinMax(0, 6, 0, new TimeValue(1, 1, 1, TimeValueFlags.Incomplete)));
		f.Step(1, records[1], _ =>
			f.AssertDestAtWithMinMax(0, 6, 0, new TimeValue(1, 1, 1, TimeValueFlags.Good | TimeValueFlags.Incomplete)));
		f.Step(2, records[2], _ =>
			f.AssertDestAtWithMinMax(0, 6, 0, new TimeValue(1, 1, 1, TimeValueFlags.Good | TimeValueFlags.Incomplete)));
		f.Step(3, records[3], _ =>
			f.AssertDestAtWithMinMax(0, 6, 0, new TimeValue(1, 1, 1, TimeValueFlags.Error | TimeValueFlags.Incomplete)));
		f.Step(4, records[4], _ =>
			f.AssertDestAtWithMinMax(0, 6, 0, new TimeValue(1, 1, 1, TimeValueFlags.Error | TimeValueFlags.Incomplete)));
		f.Step(5, records[5], _ =>
		{
			f.AssertDestAtWithMinMax(0, 6, 0, new TimeValue(1, 1, 1, TimeValueFlags.Error | TimeValueFlags.Incomplete));
			f.AssertDestAtWithMinMax(0, 7, 0, new TimeValue(1, 1, 1, TimeValueFlags.Warning | TimeValueFlags.Incomplete));
		});
		f.Step(6, records[6], _ =>
			f.AssertDestAtWithMinMax(0, 7, 0, new TimeValue(1, 1, 1, TimeValueFlags.Warning | TimeValueFlags.Incomplete)));
		f.Step(7, records[7], _ =>
			f.AssertDestAtWithMinMax(0, 7, 0, new TimeValue(1, 1, 1, TimeValueFlags.Warning | TimeValueFlags.Incomplete)));
		f.Step(8, records[8], _ =>
		{
			f.AssertDestAtWithMinMax(0, 7, 0, new TimeValue(1, 1, 1, TimeValueFlags.Warning | TimeValueFlags.Incomplete));
			f.AssertDestAtWithMinMax(0, 8, 0, new TimeValue(1, 1, 1, TimeValueFlags.Incomplete));
		});
		f.Step(9, records[9], _ =>
			f.AssertDestAtWithMinMax(0, 8, 0, new TimeValue(1, 1, 1, TimeValueFlags.Implausible | TimeValueFlags.Incomplete)));
		f.Step(10, records[10], _ =>
		{
			f.AssertDestAtWithMinMax(0, 8, 0, new TimeValue(1, 1, 1, TimeValueFlags.Implausible));
			f.AssertDestAtWithMinMax(0, 9, 0, new TimeValue(1, 1, 1, TimeValueFlags.Implausible));
			f.AssertDestAtWithMinMax(0, 10, 0, new TimeValue(1, 1, 1, TimeValueFlags.Implausible | TimeValueFlags.Incomplete));
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void AggregateExistingData()
	{
		using var f = new SeriesFixture();
		TimeValue[] records =
		[
			new TimeValue(f.At(0,  6,  0),  1),
			new TimeValue(f.At(0,  6,  6),  2),
			new TimeValue(f.At(0,  7,  0),  3),
			new TimeValue(f.At(0,  7, 30),  4),
			new TimeValue(f.At(0,  8,  0),  5),
			new TimeValue(f.At(0,  8, 15),  6),
			new TimeValue(f.At(0,  8, 30),  7),
			new TimeValue(f.At(0,  8, 30),  8),
			new TimeValue(f.At(0,  8, 15),  9),
			new TimeValue(f.At(0,  8, 45), 10),
			new TimeValue(f.At(0,  9, 15), 11),
			new TimeValue(f.At(0,  9, 30), 12),
			new TimeValue(f.At(0, 13, 30), 13),
			new TimeValue(f.At(0, 14,  0), 14),
			new TimeValue(f.At(0, 10, 12), 15),
			new TimeValue(f.At(0, 15, 45), 16),
			new TimeValue(f.At(-2, 4,  0), 17),
			new TimeValue(f.At(0,  2,  0), 18),
		];

		foreach (var record in records)
		{
			f.Source.AddOrUpdate(record);
		}

		using var aggregator = new MinimumAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		foreach (var record in records)
		{
			aggregator.Add(record);
		}

		Assert.IsTrue(f.GetDestAt(0, 1, 0).IsEmpty);
		AssertRecordNoTime(new TimeValue(18), f.GetDestAt(0, 2, 0));
		AssertRecordNoTime(new TimeValue(18), f.GetDestAt(0, 3, 0));
		AssertRecordNoTime(new TimeValue(18), f.GetDestAt(0, 4, 0));
		AssertRecordNoTime(new TimeValue(18), f.GetDestAt(0, 5, 0));
		AssertRecordNoTime(new TimeValue(1), f.GetDestAt(0, 6, 0));
		AssertRecordNoTime(new TimeValue(3), f.GetDestAt(0, 7, 0));
		AssertRecordNoTime(new TimeValue(5), f.GetDestAt(0, 8, 0));
		AssertRecordNoTime(new TimeValue(10), f.GetDestAt(0, 9, 0));
		AssertRecordNoTime(new TimeValue(12), f.GetDestAt(0, 10, 0));
		AssertRecordNoTime(new TimeValue(15), f.GetDestAt(0, 11, 0));
		AssertRecordNoTime(new TimeValue(15), f.GetDestAt(0, 12, 0));
		AssertRecordNoTime(new TimeValue(13), f.GetDestAt(0, 13, 0));
		AssertRecordNoTime(new TimeValue(14), f.GetDestAt(0, 14, 0));
		AssertRecordNoTime(new TimeValue(14, TimeValueFlags.Incomplete), f.GetDestAt(0, 15, 0));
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
				else if (time.Minute < 40)
				{
					Assert.IsTrue(currentDest2Record.IsMissing);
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
