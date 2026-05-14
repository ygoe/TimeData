using Unclassified.TimeData.Aggregations;
using Unclassified.TimeData.Storage;
using static Unclassified.TimeData.UnitTests.TestHelper;

namespace Unclassified.TimeData.UnitTests;

[TestClass]
public class AverageAggregatorShould
{
	private object? lastEventSender;
	private TimeValue lastAddedRecord;

	private void OnRecordAdded(object? sender, TimeValue record)
	{
		lastEventSender = sender;
		lastAddedRecord = record;
	}

	// TODO: Add a test that aggregates with and without an intermediate level and compare the end result values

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

		using var aggregator = new AverageAggregator(sourceSeries, destSeries);
		aggregator.Initialize();
		destSeries.RecordAdded += OnRecordAdded;

		for (int i = 0; i < records.Length; i++)
		{
			sourceSeries.AddOrUpdate(records[i]);

			if (i == 0)
			{
				Assert.AreEqual(GetUtcTime(today, 0, 6, 0), aggregator.IntervalStart);
				Assert.AreEqual(destSeries, lastEventSender);
				AssertRecordWithMinMaxNoTime(new TimeValue(1, 1, 1, TimeValueFlags.Incomplete), lastAddedRecord);
				AssertRecordWithMinMaxNoTime(new TimeValue(1, 1, 1, TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 6, 0)));
			}
			if (i == 1)
			{
				Assert.AreEqual(GetUtcTime(today, 0, 6, 0, 0), aggregator.IntervalStart);
				AssertRecordWithMinMaxNoTime(new TimeValue(1, 1, 2, TimeValueFlags.Incomplete), lastAddedRecord);
				AssertRecordWithMinMaxNoTime(new TimeValue(1, 1, 2, TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 6, 0)));
			}
			if (i == 2)
			{
				Assert.AreEqual(GetUtcTime(today, 0, 7, 0, 0), aggregator.IntervalStart);
				AssertRecordWithMinMaxNoTime(new TimeValue(1.9, 1, 2), destSeries.Get(GetUtcTime(today, 0, 6, 0)));
				AssertRecordWithMinMaxNoTime(new TimeValue(3, 3, 3, TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 7, 0)));
			}
			if (i == 3)
			{
				Assert.AreEqual(GetUtcTime(today, 0, 7, 0, 0), aggregator.IntervalStart);
				AssertRecordWithMinMaxNoTime(new TimeValue(1.9, 1, 2), destSeries.Get(GetUtcTime(today, 0, 6, 0)));
				AssertRecordWithMinMaxNoTime(new TimeValue(3, 3, 4, TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 7, 0)));
			}
			if (i == 4)
			{
				Assert.AreEqual(GetUtcTime(today, 0, 8, 0, 0), aggregator.IntervalStart);
				AssertRecordWithMinMaxNoTime(new TimeValue(1.9, 1, 2), destSeries.Get(GetUtcTime(today, 0, 6, 0)));
				AssertRecordWithMinMaxNoTime(new TimeValue(3.5, 3, 4), destSeries.Get(GetUtcTime(today, 0, 7, 0)));
				AssertRecordWithMinMaxNoTime(new TimeValue(5, 5, 5, TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 8, 0)));
			}
			if (i == 6)
			{
				Assert.AreEqual(GetUtcTime(today, 0, 8, 0, 0), aggregator.IntervalStart);
				AssertRecordWithMinMaxNoTime(new TimeValue(5.5, 5, 7, TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 8, 0)));
			}
			if (i == 7)
			{
				Assert.AreEqual(GetUtcTime(today, 0, 8, 0, 0), aggregator.IntervalStart);
				AssertRecordWithMinMaxNoTime(new TimeValue(5.5, 5, 8, TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 8, 0)));
			}
			if (i == 8)
			{
				Assert.AreEqual(GetUtcTime(today, 0, 8, 0, 0), aggregator.IntervalStart);
				AssertRecordWithMinMaxNoTime(new TimeValue(7, 5, 9, TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 8, 0)));
			}
			if (i == 9)
			{
				Assert.AreEqual(GetUtcTime(today, 0, 8, 0, 0), aggregator.IntervalStart);
				AssertRecordWithMinMaxNoTime(new TimeValue(7 + 1.0 / 3, 5, 10, TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 8, 0)));
			}
			if (i == 10)
			{
				Assert.AreEqual(GetUtcTime(today, 0, 9, 0, 0), aggregator.IntervalStart);
				AssertRecordWithMinMaxNoTime(new TimeValue(8, 5, 10), destSeries.Get(GetUtcTime(today, 0, 8, 0)));
				AssertRecordWithMinMaxNoTime(new TimeValue(10, 11, 11, TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 9, 0)));
			}
			if (i == 11)
			{
				Assert.AreEqual(GetUtcTime(today, 0, 9, 0, 0), aggregator.IntervalStart);
				AssertRecordWithMinMaxNoTime(new TimeValue(10.5, 11, 12, TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 9, 0)));
			}
			if (i == 12)
			{
				Assert.AreEqual(GetUtcTime(today, 0, 13, 0, 0), aggregator.IntervalStart);
				AssertRecordWithMinMaxNoTime(new TimeValue(11.25, 11, 12), destSeries.Get(GetUtcTime(today, 0, 9, 0)));
				AssertRecordWithMinMaxNoTime(new TimeValue(12, 12, 12), destSeries.Get(GetUtcTime(today, 0, 10, 0)));
				AssertRecordWithMinMaxNoTime(new TimeValue(12, 12, 12), destSeries.Get(GetUtcTime(today, 0, 11, 0)));
				AssertRecordWithMinMaxNoTime(new TimeValue(12, 12, 12), destSeries.Get(GetUtcTime(today, 0, 12, 0)));
				AssertRecordWithMinMaxNoTime(new TimeValue(12, 13, 13, TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 13, 0)));
				Assert.IsTrue(destSeries.Get(GetUtcTime(today, 0, 14, 0)).IsEmpty);
			}
			if (i == 13)
			{
				Assert.AreEqual(GetUtcTime(today, 0, 14, 0, 0), aggregator.IntervalStart);
				AssertRecordWithMinMaxNoTime(new TimeValue(12, 12, 12), destSeries.Get(GetUtcTime(today, 0, 12, 0)));
				AssertRecordWithMinMaxNoTime(new TimeValue(12.5, 13, 13), destSeries.Get(GetUtcTime(today, 0, 13, 0)));
				AssertRecordWithMinMaxNoTime(new TimeValue(14, 14, 14, TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 14, 0)));
			}
			if (i == 14)
			{
				Assert.AreEqual(GetUtcTime(today, 0, 10, 0, 0), aggregator.IntervalStart);
				AssertRecordWithMinMaxNoTime(new TimeValue(14.4, 15, 15), destSeries.Get(GetUtcTime(today, 0, 10, 0)));
				AssertRecordWithMinMaxNoTime(new TimeValue(15, 15, 15), destSeries.Get(GetUtcTime(today, 0, 11, 0)));
				AssertRecordWithMinMaxNoTime(new TimeValue(15, 15, 15), destSeries.Get(GetUtcTime(today, 0, 12, 0)));
				AssertRecordWithMinMaxNoTime(new TimeValue(14, 13, 13), destSeries.Get(GetUtcTime(today, 0, 13, 0)));
			}
			if (i == 15)
			{
				Assert.AreEqual(GetUtcTime(today, 0, 15, 0, 0), aggregator.IntervalStart);
				AssertRecordWithMinMaxNoTime(new TimeValue(14, 13, 13), destSeries.Get(GetUtcTime(today, 0, 13, 0)));
				AssertRecordWithMinMaxNoTime(new TimeValue(14, 14, 14), destSeries.Get(GetUtcTime(today, 0, 14, 0)));
				AssertRecordWithMinMaxNoTime(new TimeValue(14, 16, 16, TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 15, 0)));
			}
			if (i == 16)
			{
				// No change, value too old
				Assert.AreEqual(GetUtcTime(today, 0, 15, 0, 0), aggregator.IntervalStart);
				Assert.IsTrue(destSeries.Get(GetUtcTime(today, 0, 1, 0)).IsEmpty);
				Assert.IsTrue(destSeries.Get(GetUtcTime(today, 0, 5, 0)).IsEmpty);
				AssertRecordWithMinMaxNoTime(new TimeValue(1.9, 1, 2), destSeries.Get(GetUtcTime(today, 0, 6, 0)));
			}
			if (i == 17)
			{
				// First intervals updated
				Assert.AreEqual(GetUtcTime(today, 0, 2, 0, 0), aggregator.IntervalStart);
				Assert.IsTrue(destSeries.Get(GetUtcTime(today, 0, 1, 0)).IsEmpty);
				AssertRecordWithMinMaxNoTime(new TimeValue(18, 18, 18), destSeries.Get(GetUtcTime(today, 0, 2, 0)));
				AssertRecordWithMinMaxNoTime(new TimeValue(18, 18, 18), destSeries.Get(GetUtcTime(today, 0, 3, 0)));
				AssertRecordWithMinMaxNoTime(new TimeValue(18, 18, 18), destSeries.Get(GetUtcTime(today, 0, 4, 0)));
				AssertRecordWithMinMaxNoTime(new TimeValue(18, 18, 18), destSeries.Get(GetUtcTime(today, 0, 5, 0)));
				AssertRecordWithMinMaxNoTime(new TimeValue(1.9, 1, 2), destSeries.Get(GetUtcTime(today, 0, 6, 0)));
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
			new TimeValue(GetUtcTime(today, 0, 7, 30), 4),   // 3
			new TimeValue(GetUtcTime(today, 0, 8, 0), 5, TimeValueFlags.Missing),   // 4
			new TimeValue(GetUtcTime(today, 0, 8, 15), 6),   // 5
			new TimeValue(GetUtcTime(today, 0, 8, 45), 7, TimeValueFlags.Missing),   // 6
			new TimeValue(GetUtcTime(today, 0, 10, 15), 8),   // 7
			new TimeValue(GetUtcTime(today, 0, 11, 00), 9, TimeValueFlags.Missing),   // 8
			new TimeValue(GetUtcTime(today, 0, 13, 00), 10),   // 9
		];

		using var sourceSeries = new FlexibleTimeSeries(tempDir.FullName, "src_", sourceConfig);
		using var destSeries = new FixedTimeSeries(tempDir.FullName, destConfig.Interval.ToString(), destConfig);

		using var aggregator = new AverageAggregator(sourceSeries, destSeries);
		aggregator.Initialize();

		for (int i = 0; i < records.Length; i++)
		{
			sourceSeries.AddOrUpdate(records[i]);

			if (i == 0)
			{
				Assert.AreEqual(GetUtcTime(today, 0, 6, 0), aggregator.IntervalStart);
				AssertRecordWithMinMaxNoTime(new TimeValue(1, 1, 1, TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 6, 0)));
			}
			if (i == 1)
			{
				Assert.AreEqual(GetUtcTime(today, 0, 6, 0), aggregator.IntervalStart);
				AssertRecordWithMinMaxNoTime(new TimeValue(1, 1, 1, TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 6, 0)));
			}
			if (i == 2)
			{
				Assert.AreEqual(GetUtcTime(today, 0, 6, 0), aggregator.IntervalStart);
				AssertRecordWithMinMaxNoTime(new TimeValue(1, 1, 3, TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 6, 0)));
			}
			if (i == 3)
			{
				Assert.AreEqual(GetUtcTime(today, 0, 7, 0), aggregator.IntervalStart);
				AssertRecordWithMinMaxNoTime(new TimeValue(2 + 2.0 / 3, 1, 3, TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 6, 0)));
				AssertRecordWithMinMaxNoTime(new TimeValue(3, 4, 4, TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 7, 0)));
			}
			if (i == 4)
			{
				Assert.AreEqual(GetUtcTime(today, 0, 8, 0), aggregator.IntervalStart);
				AssertRecordWithMinMaxNoTime(new TimeValue(3.5, 4, 4), destSeries.Get(GetUtcTime(today, 0, 7, 0)));
				Assert.IsTrue(destSeries.Get(GetUtcTime(today, 0, 8, 0)).IsMissing);
			}
			if (i == 5)
			{
				Assert.AreEqual(GetUtcTime(today, 0, 8, 0), aggregator.IntervalStart);
				AssertRecordWithMinMaxNoTime(new TimeValue(6, 6, 6, TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 8, 0)));
			}
			if (i == 6)
			{
				Assert.AreEqual(GetUtcTime(today, 0, 8, 0), aggregator.IntervalStart);
				AssertRecordWithMinMaxNoTime(new TimeValue(6, 6, 6, TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 8, 0)));
			}
			if (i == 7)
			{
				Assert.AreEqual(GetUtcTime(today, 0, 10, 0), aggregator.IntervalStart);
				AssertRecordWithMinMaxNoTime(new TimeValue(6, 6, 6, TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 8, 0)));
				Assert.IsTrue(destSeries.Get(GetUtcTime(today, 0, 9, 0)).IsMissing);
				AssertRecordWithMinMaxNoTime(new TimeValue(8, 8, 8, TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 10, 0)));

				// Now simulate some delay and finish the current interval as the next one starts
				aggregator.FinishInterval(GetUtcTime(today, 0, 11, 00));

				AssertRecordWithMinMaxNoTime(new TimeValue(8, 8, 8, TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 11, 0)));
			}
			if (i == 8)
			{
				Assert.AreEqual(GetUtcTime(today, 0, 11, 0), aggregator.IntervalStart);
				Assert.IsTrue(destSeries.Get(GetUtcTime(today, 0, 11, 0)).IsMissing);
			}
			if (i == 9)
			{
				Assert.AreEqual(GetUtcTime(today, 0, 13, 0), aggregator.IntervalStart);
				Assert.IsTrue(destSeries.Get(GetUtcTime(today, 0, 11, 0)).IsMissing);
				Assert.IsTrue(destSeries.Get(GetUtcTime(today, 0, 12, 0)).IsMissing);
				// NOTE: For an empty interval after a missing record, the empty record would be
				// more suitable, but that's way harder to generate, so we just keep the missing
				// rating forever until some value appears again.
				AssertRecordWithMinMaxNoTime(new TimeValue(10, 10, 10, TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 13, 0)));
			}
		}
	}

	[TestMethod]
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

		using var aggregator = new AverageAggregator(sourceSeries, destSeries);
		aggregator.Initialize();

		for (int i = 0; i < records.Length; i++)
		{
			sourceSeries.AddOrUpdate(records[i]);

			if (i == 0)
			{
				AssertRecordWithMinMaxNoTime(new TimeValue(1, 1, 1, TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 6, 0)));
			}
			if (i == 1)
			{
				AssertRecordWithMinMaxNoTime(new TimeValue(1, 1, 1, TimeValueFlags.Good | TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 6, 0)));
			}
			if (i == 2)
			{
				AssertRecordWithMinMaxNoTime(new TimeValue(1, 1, 1, TimeValueFlags.Good | TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 6, 0)));
			}
			if (i == 3)
			{
				AssertRecordWithMinMaxNoTime(new TimeValue(1, 1, 1, TimeValueFlags.Error | TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 6, 0)));
			}
			if (i == 4)
			{
				AssertRecordWithMinMaxNoTime(new TimeValue(1, 1, 1, TimeValueFlags.Error | TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 6, 0)));
			}
			if (i == 5)
			{
				AssertRecordWithMinMaxNoTime(new TimeValue(1, 1, 1, TimeValueFlags.Error | TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 6, 0)));
				AssertRecordWithMinMaxNoTime(new TimeValue(1, 1, 1, TimeValueFlags.Warning | TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 7, 0)));
			}
			if (i == 6)
			{
				AssertRecordWithMinMaxNoTime(new TimeValue(1, 1, 1, TimeValueFlags.Warning | TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 7, 0)));
			}
			if (i == 7)
			{
				AssertRecordWithMinMaxNoTime(new TimeValue(1, 1, 1, TimeValueFlags.Warning | TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 7, 0)));
			}
			if (i == 8)
			{
				AssertRecordWithMinMaxNoTime(new TimeValue(1, 1, 1, TimeValueFlags.Warning | TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 7, 0)));
				AssertRecordWithMinMaxNoTime(new TimeValue(1, 1, 1, TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 8, 0)));
			}
			if (i == 9)
			{
				AssertRecordWithMinMaxNoTime(new TimeValue(1, 1, 1, TimeValueFlags.Implausible | TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 8, 0)));
			}
			if (i == 10)
			{
				AssertRecordWithMinMaxNoTime(new TimeValue(1, 1, 1, TimeValueFlags.Implausible), destSeries.Get(GetUtcTime(today, 0, 8, 0)));
				AssertRecordWithMinMaxNoTime(new TimeValue(1, 1, 1, TimeValueFlags.Implausible), destSeries.Get(GetUtcTime(today, 0, 9, 0)));
				AssertRecordWithMinMaxNoTime(new TimeValue(1, 1, 1, TimeValueFlags.Implausible | TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 10, 0)));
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
		using var aggregator = new AverageAggregator(sourceSeries, destSeries);
		aggregator.Initialize();

		foreach (var record in records)
		{
			aggregator.Add(record);
		}

		Assert.IsTrue(destSeries.Get(GetUtcTime(today, 0, 1, 0)).IsEmpty);
		AssertRecordWithMinMaxNoTime(new TimeValue(18, 18, 18), destSeries.Get(GetUtcTime(today, 0, 2, 0)));
		AssertRecordWithMinMaxNoTime(new TimeValue(18, 18, 18), destSeries.Get(GetUtcTime(today, 0, 3, 0)));
		AssertRecordWithMinMaxNoTime(new TimeValue(18, 18, 18), destSeries.Get(GetUtcTime(today, 0, 4, 0)));
		AssertRecordWithMinMaxNoTime(new TimeValue(18, 18, 18), destSeries.Get(GetUtcTime(today, 0, 5, 0)));
		AssertRecordWithMinMaxNoTime(new TimeValue(1.9, 1, 2), destSeries.Get(GetUtcTime(today, 0, 6, 0)));
		AssertRecordWithMinMaxNoTime(new TimeValue(3.5, 3, 4), destSeries.Get(GetUtcTime(today, 0, 7, 0)));
		AssertRecordWithMinMaxNoTime(new TimeValue(8, 5, 10), destSeries.Get(GetUtcTime(today, 0, 8, 0)));
		AssertRecordWithMinMaxNoTime(new TimeValue(11.25, 11, 12), destSeries.Get(GetUtcTime(today, 0, 9, 0)));
		AssertRecordWithMinMaxNoTime(new TimeValue(14.4, 15, 15), destSeries.Get(GetUtcTime(today, 0, 10, 0)));
		AssertRecordWithMinMaxNoTime(new TimeValue(15, 15, 15), destSeries.Get(GetUtcTime(today, 0, 11, 0)));
		AssertRecordWithMinMaxNoTime(new TimeValue(15, 15, 15), destSeries.Get(GetUtcTime(today, 0, 12, 0)));
		AssertRecordWithMinMaxNoTime(new TimeValue(14, 13, 13), destSeries.Get(GetUtcTime(today, 0, 13, 0)));
		AssertRecordWithMinMaxNoTime(new TimeValue(14, 14, 14), destSeries.Get(GetUtcTime(today, 0, 14, 0)));
		AssertRecordWithMinMaxNoTime(new TimeValue(14, 16, 16, TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 15, 0)));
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
		var startTime = DateTime.UtcNow.Date.AddHours(9);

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

			//var latestSourceRecords = sourceSeries.GetLatest(time, 1).ToArray();
			//Assert.AreEqual(1, latestSourceRecords.Length);
			//Assert.AreEqual(time, latestSourceRecords[0].Time);
			//Assert.AreEqual(value, latestSourceRecords[0].Value);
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
		var startTime = DateTime.UtcNow.Date.AddHours(9);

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
