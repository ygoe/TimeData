using Unclassified.TimeData.Aggregations;
using Unclassified.TimeData.Storage;
using static Unclassified.TimeData.UnitTests.TestHelper;

namespace Unclassified.TimeData.UnitTests;

[TestClass]
public class DifferenceAggregatorShould
{
	private object? lastEventSender;
	private TimeValue lastAddedRecord;

	private void OnRecordAdded(object? sender, TimeValue record)
	{
		lastEventSender = sender;
		lastAddedRecord = record;
	}

	[TestMethod]
	public void Aggregate()
	{
		using var tempDir = new TempDirectory();
		var sourceConfig = new TimeSeriesConfig()
		{
			StorageType = TimeSeriesStorageType.Float64,
			Interval = Duration.Parse("PT1H"),
			Length = Duration.Parse("P1D")
		};
		var destConfig = new TimeSeriesConfig()
		{
			StorageType = TimeSeriesStorageType.Float64,
			Interval = Duration.Parse("PT1H"),
			Length = Duration.Parse("P1D"),
			HasMinMaxValues = true
		};
		var today = DateTime.UtcNow.Date;
		TimeValue[] records = [
			new TimeValue(GetUtcTime(today, 0, 6, 0), 1),   // 0
			new TimeValue(GetUtcTime(today, 0, 6, 6), 2),   // 1
			new TimeValue(GetUtcTime(today, 0, 7, 0), 3),   // 2
			new TimeValue(GetUtcTime(today, 0, 7, 30), 4),   // 3
			new TimeValue(GetUtcTime(today, 0, 8, 0), 5),   // 4
			new TimeValue(GetUtcTime(today, 0, 8, 15), 6),   // 5
			new TimeValue(GetUtcTime(today, 0, 8, 30), 7),   // 6
			new TimeValue(GetUtcTime(today, 0, 8, 30), 8),   // 7
			new TimeValue(GetUtcTime(today, 0, 8, 15), 9),   // 8
			new TimeValue(GetUtcTime(today, 0, 8, 45), 10),   // 9
			new TimeValue(GetUtcTime(today, 0, 9, 15), 11),   // 10
			new TimeValue(GetUtcTime(today, 0, 9, 30), 12),   // 11
			new TimeValue(GetUtcTime(today, 0, 13, 30), 13),   // 12
			new TimeValue(GetUtcTime(today, 0, 14, 0), 14),   // 13
			new TimeValue(GetUtcTime(today, 0, 10, 12), 15),   // 14
			new TimeValue(GetUtcTime(today, 0, 15, 45), 16),   // 15
			new TimeValue(GetUtcTime(today, -2, 4, 0), 17),   // 16
			new TimeValue(GetUtcTime(today, 0, 2, 0), 18),   // 17
		];

		using var sourceSeries = new FlexibleTimeSeries(tempDir.FullName, "src_", sourceConfig);
		using var destSeries = new FixedTimeSeries(tempDir.FullName, destConfig.Interval.ToString(), destConfig);

		using var aggregator = new DifferenceAggregator(sourceSeries, destSeries, false, null, null);
		aggregator.Initialize();
		destSeries.RecordAdded += OnRecordAdded;

		for (int i = 0; i < records.Length; i++)
		{
			sourceSeries.AddOrUpdate(records[i]);

			if (i == 0)
			{
				Assert.AreEqual(GetUtcTime(today, 0, 6, 0), aggregator.IntervalStart);
				Assert.IsTrue(destSeries.Get(GetUtcTime(today, 0, 6, 0)).IsEmpty);
			}
			if (i == 1)
			{
				Assert.AreEqual(GetUtcTime(today, 0, 6, 0, 0), aggregator.IntervalStart);
				Assert.AreEqual(destSeries, lastEventSender);
				AssertRecordNoTime(new TimeValue(1, TimeValueFlags.Incomplete), lastAddedRecord);
				AssertRecordNoTime(new TimeValue(1, TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 6, 0)));
			}
			if (i == 2)
			{
				Assert.AreEqual(GetUtcTime(today, 0, 7, 0, 0), aggregator.IntervalStart);
				AssertRecordNoTime(new TimeValue(1), destSeries.Get(GetUtcTime(today, 0, 6, 0)));
				AssertRecordNoTime(new TimeValue(1, TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 7, 0)));
			}
			if (i == 3)
			{
				Assert.AreEqual(GetUtcTime(today, 0, 7, 0, 0), aggregator.IntervalStart);
				AssertRecordNoTime(new TimeValue(1), destSeries.Get(GetUtcTime(today, 0, 6, 0)));
				AssertRecordNoTime(new TimeValue(2, TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 7, 0)));
			}
			if (i == 4)
			{
				Assert.AreEqual(GetUtcTime(today, 0, 8, 0, 0), aggregator.IntervalStart);
				AssertRecordNoTime(new TimeValue(1), destSeries.Get(GetUtcTime(today, 0, 6, 0)));
				AssertRecordNoTime(new TimeValue(2), destSeries.Get(GetUtcTime(today, 0, 7, 0)));
				AssertRecordNoTime(new TimeValue(1, TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 8, 0)));
			}
			if (i == 6)
			{
				Assert.AreEqual(GetUtcTime(today, 0, 8, 0, 0), aggregator.IntervalStart);
				AssertRecordNoTime(new TimeValue(3, TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 8, 0)));
			}
			if (i == 7)
			{
				Assert.AreEqual(GetUtcTime(today, 0, 8, 0, 0), aggregator.IntervalStart);
				AssertRecordNoTime(new TimeValue(4, TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 8, 0)));
			}
			if (i == 8)
			{
				Assert.AreEqual(GetUtcTime(today, 0, 8, 0, 0), aggregator.IntervalStart);
				AssertRecordNoTime(new TimeValue(4, TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 8, 0)));
			}
			if (i == 9)
			{
				Assert.AreEqual(GetUtcTime(today, 0, 8, 0, 0), aggregator.IntervalStart);
				AssertRecordNoTime(new TimeValue(6, TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 8, 0)));
			}
			if (i == 10)
			{
				Assert.AreEqual(GetUtcTime(today, 0, 9, 0, 0), aggregator.IntervalStart);
				AssertRecordNoTime(new TimeValue(6), destSeries.Get(GetUtcTime(today, 0, 8, 0)));
				AssertRecordNoTime(new TimeValue(1, TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 9, 0)));
			}
			if (i == 11)
			{
				Assert.AreEqual(GetUtcTime(today, 0, 9, 0, 0), aggregator.IntervalStart);
				AssertRecordNoTime(new TimeValue(2, TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 9, 0)));
			}
			if (i == 12)
			{
				Assert.AreEqual(GetUtcTime(today, 0, 13, 0, 0), aggregator.IntervalStart);
				AssertRecordNoTime(new TimeValue(2), destSeries.Get(GetUtcTime(today, 0, 9, 0)));
				Assert.IsTrue(destSeries.Get(GetUtcTime(today, 0, 10, 0)).IsEmpty);
				Assert.IsTrue(destSeries.Get(GetUtcTime(today, 0, 11, 0)).IsEmpty);
				Assert.IsTrue(destSeries.Get(GetUtcTime(today, 0, 12, 0)).IsEmpty);
				AssertRecordNoTime(new TimeValue(1, TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 13, 0)));
				Assert.IsTrue(destSeries.Get(GetUtcTime(today, 0, 14, 0)).IsEmpty);
			}
			if (i == 13)
			{
				Assert.AreEqual(GetUtcTime(today, 0, 14, 0, 0), aggregator.IntervalStart);
				Assert.IsTrue(destSeries.Get(GetUtcTime(today, 0, 12, 0)).IsEmpty);
				AssertRecordNoTime(new TimeValue(1), destSeries.Get(GetUtcTime(today, 0, 13, 0)));
				AssertRecordNoTime(new TimeValue(1, TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 14, 0)));
			}
			if (i == 14)
			{
				Assert.AreEqual(GetUtcTime(today, 0, 10, 0, 0), aggregator.IntervalStart);
				AssertRecordNoTime(new TimeValue(3), destSeries.Get(GetUtcTime(today, 0, 10, 0)));
				Assert.IsTrue(destSeries.Get(GetUtcTime(today, 0, 11, 0)).IsEmpty);
				Assert.IsTrue(destSeries.Get(GetUtcTime(today, 0, 12, 0)).IsEmpty);
				AssertRecordNoTime(new TimeValue(-2), destSeries.Get(GetUtcTime(today, 0, 13, 0)));
			}
			if (i == 15)
			{
				Assert.AreEqual(GetUtcTime(today, 0, 15, 0, 0), aggregator.IntervalStart);
				AssertRecordNoTime(new TimeValue(-2), destSeries.Get(GetUtcTime(today, 0, 13, 0)));
				AssertRecordNoTime(new TimeValue(1), destSeries.Get(GetUtcTime(today, 0, 14, 0)));
				AssertRecordNoTime(new TimeValue(2, TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 15, 0)));
			}
			if (i == 16)
			{
				// No change, value too old
				Assert.AreEqual(GetUtcTime(today, 0, 15, 0, 0), aggregator.IntervalStart);
				Assert.IsTrue(destSeries.Get(GetUtcTime(today, 0, 1, 0)).IsEmpty);
				Assert.IsTrue(destSeries.Get(GetUtcTime(today, 0, 5, 0)).IsEmpty);
				AssertRecordNoTime(new TimeValue(1), destSeries.Get(GetUtcTime(today, 0, 6, 0)));
			}
			if (i == 17)
			{
				// First intervals updated
				Assert.AreEqual(GetUtcTime(today, 0, 2, 0, 0), aggregator.IntervalStart);
				Assert.IsTrue(destSeries.Get(GetUtcTime(today, 0, 1, 0)).IsEmpty);
				AssertRecordNoTime(new TimeValue(1), destSeries.Get(GetUtcTime(today, 0, 2, 0)));
				Assert.IsTrue(destSeries.Get(GetUtcTime(today, 0, 3, 0)).IsEmpty);
				Assert.IsTrue(destSeries.Get(GetUtcTime(today, 0, 4, 0)).IsEmpty);
				Assert.IsTrue(destSeries.Get(GetUtcTime(today, 0, 5, 0)).IsEmpty);
				AssertRecordNoTime(new TimeValue(-16), destSeries.Get(GetUtcTime(today, 0, 6, 0)));
			}
		}
	}

	[TestMethod]
	public void AggregateWithMissing()
	{
		using var tempDir = new TempDirectory();
		var sourceConfig = new TimeSeriesConfig()
		{
			StorageType = TimeSeriesStorageType.Float64,
			Interval = Duration.Parse("PT1H"),
			Length = Duration.Parse("P1D")
		};
		var destConfig = new TimeSeriesConfig()
		{
			StorageType = TimeSeriesStorageType.Float64,
			Interval = Duration.Parse("PT1H"),
			Length = Duration.Parse("P1D"),
			HasMinMaxValues = true
		};
		var today = DateTime.UtcNow.Date;
		TimeValue[] records = [
			new TimeValue(GetUtcTime(today, 0, 6, 0), 1),   // 0
			new TimeValue(GetUtcTime(today, 0, 6, 6), 2, TimeValueFlags.Missing),   // 1
			new TimeValue(GetUtcTime(today, 0, 6, 30), 3),   // 2
			new TimeValue(GetUtcTime(today, 0, 6, 45), 3),   // 3
			new TimeValue(GetUtcTime(today, 0, 7, 30), 4),   // 4
			new TimeValue(GetUtcTime(today, 0, 8, 0), 5, TimeValueFlags.Missing),   // 5
			new TimeValue(GetUtcTime(today, 0, 8, 15), 6),   // 6
			new TimeValue(GetUtcTime(today, 0, 8, 45), 10, TimeValueFlags.Missing),   // 7
			new TimeValue(GetUtcTime(today, 0, 10, 15), 11),   // 8
			new TimeValue(GetUtcTime(today, 0, 10, 20), 11),   // 9
			new TimeValue(GetUtcTime(today, 0, 11, 00), 12, TimeValueFlags.Missing),   // 10
			new TimeValue(GetUtcTime(today, 0, 13, 00), 13),   // 11
		];

		using var sourceSeries = new FlexibleTimeSeries(tempDir.FullName, "src_", sourceConfig);
		using var destSeries = new FixedTimeSeries(tempDir.FullName, destConfig.Interval.ToString(), destConfig);

		using var aggregator = new DifferenceAggregator(sourceSeries, destSeries, false, null, null);
		aggregator.Initialize();

		for (int i = 0; i < records.Length; i++)
		{
			sourceSeries.AddOrUpdate(records[i]);

			if (i == 0)
			{
				Assert.AreEqual(GetUtcTime(today, 0, 6, 0), aggregator.IntervalStart);
				Assert.IsTrue(destSeries.Get(GetUtcTime(today, 0, 6, 0)).IsEmpty);
			}
			if (i == 1)
			{
				Assert.AreEqual(GetUtcTime(today, 0, 6, 0), aggregator.IntervalStart);
				Assert.IsTrue(destSeries.Get(GetUtcTime(today, 0, 6, 0)).IsEmpty);
			}
			if (i == 2)
			{
				Assert.AreEqual(GetUtcTime(today, 0, 6, 0), aggregator.IntervalStart);
				Assert.IsTrue(destSeries.Get(GetUtcTime(today, 0, 6, 0)).IsEmpty);
			}
			if (i == 3)
			{
				Assert.AreEqual(GetUtcTime(today, 0, 6, 0), aggregator.IntervalStart);
				AssertRecordNoTime(new TimeValue(0, TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 6, 0)));
			}
			if (i == 4)
			{
				Assert.AreEqual(GetUtcTime(today, 0, 7, 0), aggregator.IntervalStart);
				AssertRecordNoTime(new TimeValue(0, TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 6, 0)));
				AssertRecordNoTime(new TimeValue(1, TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 7, 0)));
			}
			if (i == 5)
			{
				Assert.AreEqual(GetUtcTime(today, 0, 8, 0), aggregator.IntervalStart);
				AssertRecordNoTime(new TimeValue(1), destSeries.Get(GetUtcTime(today, 0, 7, 0)));
				Assert.IsTrue(destSeries.Get(GetUtcTime(today, 0, 8, 0)).IsEmpty);
			}
			if (i == 6)
			{
				Assert.AreEqual(GetUtcTime(today, 0, 8, 0), aggregator.IntervalStart);
				Assert.IsTrue(destSeries.Get(GetUtcTime(today, 0, 8, 0)).IsEmpty);
			}
			if (i == 7)
			{
				Assert.AreEqual(GetUtcTime(today, 0, 8, 0), aggregator.IntervalStart);
				Assert.IsTrue(destSeries.Get(GetUtcTime(today, 0, 8, 0)).IsEmpty);
			}
			if (i == 8)
			{
				Assert.AreEqual(GetUtcTime(today, 0, 10, 0), aggregator.IntervalStart);
				Assert.IsTrue(destSeries.Get(GetUtcTime(today, 0, 8, 0)).IsEmpty);
				Assert.IsTrue(destSeries.Get(GetUtcTime(today, 0, 9, 0)).IsEmpty);
				Assert.IsTrue(destSeries.Get(GetUtcTime(today, 0, 10, 0)).IsEmpty);
			}
			if (i == 9)
			{
				Assert.AreEqual(GetUtcTime(today, 0, 10, 0), aggregator.IntervalStart);
				AssertRecordNoTime(new TimeValue(0, TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 10, 0)));

				// Now simulate some delay and finish the current interval as the next one starts
				aggregator.FinishInterval(GetUtcTime(today, 0, 11, 00));

				// TODO: First clean up TimeValueFlags, then aggregator, then this test
				//AssertRecordNoTime(new TimeValue(0, TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 10, 0)));
			}
			if (i == 10)
			{
				Assert.AreEqual(GetUtcTime(today, 0, 11, 0), aggregator.IntervalStart);
				Assert.IsTrue(destSeries.Get(GetUtcTime(today, 0, 11, 0)).IsEmpty);
			}
			if (i == 11)
			{
				Assert.AreEqual(GetUtcTime(today, 0, 13, 0), aggregator.IntervalStart);
				Assert.IsTrue(destSeries.Get(GetUtcTime(today, 0, 11, 0)).IsEmpty);
				Assert.IsTrue(destSeries.Get(GetUtcTime(today, 0, 12, 0)).IsEmpty);
				Assert.IsTrue(destSeries.Get(GetUtcTime(today, 0, 13, 0)).IsEmpty);
			}
		}
	}

	// TODO: Disabled test below this are copied from MinimumAggregatorShould and need to be adapted for DifferenceAggregator
	//[TestMethod]
	public void AggregateWithRatingsAndFlags()
	{
		using var tempDir = new TempDirectory();
		var sourceConfig = new TimeSeriesConfig()
		{
			StorageType = TimeSeriesStorageType.Float64,
			Interval = Duration.Parse("PT1H"),
			Length = Duration.Parse("P1D")
		};
		var destConfig = new TimeSeriesConfig()
		{
			StorageType = TimeSeriesStorageType.Float64,
			Interval = Duration.Parse("PT1H"),
			Length = Duration.Parse("P1D"),
			HasMinMaxValues = true
		};
		var today = DateTime.UtcNow.Date;
		TimeValue[] records = [
			new TimeValue(GetUtcTime(today, 0, 6, 0), 1),   // 0
			new TimeValue(GetUtcTime(today, 0, 6, 6), 1, TimeValueFlags.Good),   // 1
			new TimeValue(GetUtcTime(today, 0, 6, 12), 1, TimeValueFlags.Missing),   // 2
			new TimeValue(GetUtcTime(today, 0, 6, 30), 1, TimeValueFlags.Error),   // 3
			new TimeValue(GetUtcTime(today, 0, 6, 45), 1, TimeValueFlags.Warning),   // 4
			new TimeValue(GetUtcTime(today, 0, 7, 10), 1),   // 5
			new TimeValue(GetUtcTime(today, 0, 7, 20), 1, TimeValueFlags.Incomplete),   // 6
			new TimeValue(GetUtcTime(today, 0, 7, 30), 1),   // 7
			new TimeValue(GetUtcTime(today, 0, 8, 0), 1),   // 8
			new TimeValue(GetUtcTime(today, 0, 8, 10), 1, TimeValueFlags.Implausible),   // 9
			new TimeValue(GetUtcTime(today, 0, 10, 15), 1),   // 10
		];

		using var sourceSeries = new FlexibleTimeSeries(tempDir.FullName, "src_", sourceConfig);
		using var destSeries = new FixedTimeSeries(tempDir.FullName, destConfig.Interval.ToString(), destConfig);

		using var aggregator = new DifferenceAggregator(sourceSeries, destSeries, false, null, null);
		aggregator.Initialize();

		for (int i = 0; i < records.Length; i++)
		{
			sourceSeries.AddOrUpdate(records[i]);

			if (i == 0)
			{
				AssertRecordNoTime(new TimeValue(1, 1, 1, TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 6, 0)));
			}
			if (i == 1)
			{
				AssertRecordNoTime(new TimeValue(1, 1, 1, TimeValueFlags.Good | TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 6, 0)));
			}
			if (i == 2)
			{
				AssertRecordNoTime(new TimeValue(1, 1, 1, TimeValueFlags.Good | TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 6, 0)));
			}
			if (i == 3)
			{
				AssertRecordNoTime(new TimeValue(1, 1, 1, TimeValueFlags.Error | TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 6, 0)));
			}
			if (i == 4)
			{
				AssertRecordNoTime(new TimeValue(1, 1, 1, TimeValueFlags.Error | TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 6, 0)));
			}
			if (i == 5)
			{
				AssertRecordNoTime(new TimeValue(1, 1, 1, TimeValueFlags.Error | TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 6, 0)));
				AssertRecordNoTime(new TimeValue(1, 1, 1, TimeValueFlags.Warning | TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 7, 0)));
			}
			if (i == 6)
			{
				AssertRecordNoTime(new TimeValue(1, 1, 1, TimeValueFlags.Warning | TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 7, 0)));
			}
			if (i == 7)
			{
				AssertRecordNoTime(new TimeValue(1, 1, 1, TimeValueFlags.Warning | TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 7, 0)));
			}
			if (i == 8)
			{
				AssertRecordNoTime(new TimeValue(1, 1, 1, TimeValueFlags.Warning | TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 7, 0)));
				AssertRecordNoTime(new TimeValue(1, 1, 1, TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 8, 0)));
			}
			if (i == 9)
			{
				AssertRecordNoTime(new TimeValue(1, 1, 1, TimeValueFlags.Implausible | TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 8, 0)));
			}
			if (i == 10)
			{
				AssertRecordNoTime(new TimeValue(1, 1, 1, TimeValueFlags.Implausible), destSeries.Get(GetUtcTime(today, 0, 8, 0)));
				AssertRecordNoTime(new TimeValue(1, 1, 1, TimeValueFlags.Implausible), destSeries.Get(GetUtcTime(today, 0, 9, 0)));
				AssertRecordNoTime(new TimeValue(1, 1, 1, TimeValueFlags.Implausible | TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 10, 0)));
			}
		}
	}

	[TestMethod]
	public void AggregateExistingData()
	{
		using var tempDir = new TempDirectory();
		var sourceConfig = new TimeSeriesConfig()
		{
			StorageType = TimeSeriesStorageType.Float64,
			Interval = Duration.Parse("PT1H"),
			Length = Duration.Parse("P1D")
		};
		var destConfig = new TimeSeriesConfig()
		{
			StorageType = TimeSeriesStorageType.Float64,
			Interval = Duration.Parse("PT1H"),
			Length = Duration.Parse("P1D"),
			HasMinMaxValues = true
		};
		var today = DateTime.UtcNow.Date;
		TimeValue[] records = [
			new TimeValue(GetUtcTime(today, 0, 6, 0), 1),
			new TimeValue(GetUtcTime(today, 0, 6, 6), 2),
			new TimeValue(GetUtcTime(today, 0, 7, 0), 3),
			new TimeValue(GetUtcTime(today, 0, 7, 30), 4),
			new TimeValue(GetUtcTime(today, 0, 8, 0), 5),
			new TimeValue(GetUtcTime(today, 0, 8, 15), 6),
			new TimeValue(GetUtcTime(today, 0, 8, 30), 7),
			new TimeValue(GetUtcTime(today, 0, 8, 30), 8),
			new TimeValue(GetUtcTime(today, 0, 8, 15), 9),
			new TimeValue(GetUtcTime(today, 0, 8, 45), 10),
			new TimeValue(GetUtcTime(today, 0, 9, 15), 11),
			new TimeValue(GetUtcTime(today, 0, 9, 30), 12),
			new TimeValue(GetUtcTime(today, 0, 13, 30), 13),
			new TimeValue(GetUtcTime(today, 0, 14, 0), 14),
			new TimeValue(GetUtcTime(today, 0, 10, 12), 15),
			new TimeValue(GetUtcTime(today, 0, 15, 45), 16),
			new TimeValue(GetUtcTime(today, -2, 4, 0), 17),
			new TimeValue(GetUtcTime(today, 0, 2, 0), 18),
		];

		using var sourceSeries = new FlexibleTimeSeries(tempDir.FullName, "src_", sourceConfig);

		foreach (var record in records)
		{
			sourceSeries.AddOrUpdate(record);
		}

		using var destSeries = new FixedTimeSeries(tempDir.FullName, destConfig.Interval.ToString(), destConfig);
		using var aggregator = new DifferenceAggregator(sourceSeries, destSeries, false, null, null);
		aggregator.Initialize();

		foreach (var record in records)
		{
			aggregator.Add(record);
		}

		Assert.IsTrue(destSeries.Get(GetUtcTime(today, 0, 1, 0)).IsEmpty);
		AssertRecordNoTime(new TimeValue(1), destSeries.Get(GetUtcTime(today, 0, 2, 0)));
		Assert.IsTrue(destSeries.Get(GetUtcTime(today, 0, 3, 0)).IsEmpty);
		Assert.IsTrue(destSeries.Get(GetUtcTime(today, 0, 4, 0)).IsEmpty);
		Assert.IsTrue(destSeries.Get(GetUtcTime(today, 0, 5, 0)).IsEmpty);
		AssertRecordNoTime(new TimeValue(-16), destSeries.Get(GetUtcTime(today, 0, 6, 0)));
		AssertRecordNoTime(new TimeValue(2), destSeries.Get(GetUtcTime(today, 0, 7, 0)));
		AssertRecordNoTime(new TimeValue(6), destSeries.Get(GetUtcTime(today, 0, 8, 0)));
		AssertRecordNoTime(new TimeValue(2), destSeries.Get(GetUtcTime(today, 0, 9, 0)));
		AssertRecordNoTime(new TimeValue(3), destSeries.Get(GetUtcTime(today, 0, 10, 0)));
		Assert.IsTrue(destSeries.Get(GetUtcTime(today, 0, 11, 0)).IsEmpty);
		Assert.IsTrue(destSeries.Get(GetUtcTime(today, 0, 12, 0)).IsEmpty);
		AssertRecordNoTime(new TimeValue(-2), destSeries.Get(GetUtcTime(today, 0, 13, 0)));
		AssertRecordNoTime(new TimeValue(1), destSeries.Get(GetUtcTime(today, 0, 14, 0)));
		AssertRecordNoTime(new TimeValue(2, TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 15, 0)));
	}
}
