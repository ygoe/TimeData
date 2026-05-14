using Unclassified.TimeData.Aggregations;
using Unclassified.TimeData.Storage;
using static Unclassified.TimeData.UnitTests.TestHelper;

namespace Unclassified.TimeData.UnitTests;

[TestClass]
public class DurationAggregatorShould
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
			Length = Duration.Parse("P1D")
		};
		var today = DateTime.UtcNow.Date;
		TimeValue[] records = [
			new TimeValue(GetUtcTime(today, 0, 6, 0), 1),   // 0
			new TimeValue(GetUtcTime(today, 0, 6, 6), 5),   // 1
			new TimeValue(GetUtcTime(today, 0, 7, 0), 3),   // 2
			new TimeValue(GetUtcTime(today, 0, 7, 30), 1),   // 3
			new TimeValue(GetUtcTime(today, 0, 8, 0), 10),   // 4
			new TimeValue(GetUtcTime(today, 0, 8, 15), 11),   // 5
			new TimeValue(GetUtcTime(today, 0, 8, 30), 12),   // 6
			new TimeValue(GetUtcTime(today, 0, 8, 30), 0),   // 7
			new TimeValue(GetUtcTime(today, 0, 8, 15), 4),   // 8
			new TimeValue(GetUtcTime(today, 0, 8, 45), 13),   // 9
			new TimeValue(GetUtcTime(today, 0, 9, 15), 1),   // 10
			new TimeValue(GetUtcTime(today, 0, 9, 30), 6),   // 11
			new TimeValue(GetUtcTime(today, 0, 13, 30), 1),   // 12
			new TimeValue(GetUtcTime(today, 0, 14, 0), 5),   // 13
			new TimeValue(GetUtcTime(today, 0, 10, 12), 1),   // 14
			new TimeValue(GetUtcTime(today, 0, 15, 45), 14),   // 15
			new TimeValue(GetUtcTime(today, -2, 4, 0), 1),   // 16
			new TimeValue(GetUtcTime(today, 0, 2, 0), 8),   // 17
		];

		using var sourceSeries = new FlexibleTimeSeries(tempDir.FullName, "src_", sourceConfig);
		using var destEq1Series = new FixedTimeSeries(tempDir.FullName, "eq1_" + destConfig.Interval.ToString(), destConfig);
		using var destGte5Series = new FixedTimeSeries(tempDir.FullName, "gte5_" + destConfig.Interval.ToString(), destConfig);

		using var aggregatorEq1 = new DurationAggregator(sourceSeries, destEq1Series, [(1, 1)]);
		using var aggregatorGte5 = new DurationAggregator(sourceSeries, destGte5Series, [(5, double.PositiveInfinity)]);
		aggregatorEq1.Initialize();
		aggregatorGte5.Initialize();
		destEq1Series.RecordAdded += OnRecordAdded;
		destGte5Series.RecordAdded += OnRecordAdded;

		for (int i = 0; i < records.Length; i++)
		{
			sourceSeries.AddOrUpdate(records[i]);

			if (i == 0)
			{
				Assert.AreEqual(GetUtcTime(today, 0, 6, 0), aggregatorEq1.IntervalStart);
				Assert.AreEqual(destGte5Series, lastEventSender);
				AssertRecordNoTime(new TimeValue(0, TimeValueFlags.Incomplete), destEq1Series.Get(GetUtcTime(today, 0, 6, 0)));

				AssertRecordNoTime(new TimeValue(0, TimeValueFlags.Incomplete), lastAddedRecord);
				AssertRecordNoTime(new TimeValue(0, TimeValueFlags.Incomplete), destGte5Series.Get(GetUtcTime(today, 0, 6, 0)));
			}
			if (i == 1)
			{
				Assert.AreEqual(GetUtcTime(today, 0, 6, 0, 0), aggregatorEq1.IntervalStart);
				AssertRecordNoTime(new TimeValue(360, TimeValueFlags.Incomplete), destEq1Series.Get(GetUtcTime(today, 0, 6, 0)));

				AssertRecordNoTime(new TimeValue(0, TimeValueFlags.Incomplete), destGte5Series.Get(GetUtcTime(today, 0, 6, 0)));
			}
			if (i == 2)
			{
				Assert.AreEqual(GetUtcTime(today, 0, 7, 0, 0), aggregatorEq1.IntervalStart);
				AssertRecordNoTime(new TimeValue(6 * 60), destEq1Series.Get(GetUtcTime(today, 0, 6, 0)));
				AssertRecordNoTime(new TimeValue(0, TimeValueFlags.Incomplete), destEq1Series.Get(GetUtcTime(today, 0, 7, 0)));

				AssertRecordNoTime(new TimeValue(54 * 60), destGte5Series.Get(GetUtcTime(today, 0, 6, 0)));
				AssertRecordNoTime(new TimeValue(0, TimeValueFlags.Incomplete), destGte5Series.Get(GetUtcTime(today, 0, 7, 0)));
			}
			if (i == 3)
			{
				Assert.AreEqual(GetUtcTime(today, 0, 7, 0, 0), aggregatorEq1.IntervalStart);
				AssertRecordNoTime(new TimeValue(6 * 60), destEq1Series.Get(GetUtcTime(today, 0, 6, 0)));
				AssertRecordNoTime(new TimeValue(0, TimeValueFlags.Incomplete), destEq1Series.Get(GetUtcTime(today, 0, 7, 0)));

				AssertRecordNoTime(new TimeValue(54 * 60), destGte5Series.Get(GetUtcTime(today, 0, 6, 0)));
				AssertRecordNoTime(new TimeValue(0, TimeValueFlags.Incomplete), destGte5Series.Get(GetUtcTime(today, 0, 7, 0)));
			}
			if (i == 4)
			{
				Assert.AreEqual(GetUtcTime(today, 0, 8, 0, 0), aggregatorEq1.IntervalStart);
				AssertRecordNoTime(new TimeValue(6 * 60), destEq1Series.Get(GetUtcTime(today, 0, 6, 0)));
				AssertRecordNoTime(new TimeValue(30 * 60), destEq1Series.Get(GetUtcTime(today, 0, 7, 0)));
				AssertRecordNoTime(new TimeValue(0, TimeValueFlags.Incomplete), destEq1Series.Get(GetUtcTime(today, 0, 8, 0)));

				AssertRecordNoTime(new TimeValue(54 * 60), destGte5Series.Get(GetUtcTime(today, 0, 6, 0)));
				AssertRecordNoTime(new TimeValue(0), destGte5Series.Get(GetUtcTime(today, 0, 7, 0)));
				AssertRecordNoTime(new TimeValue(0, TimeValueFlags.Incomplete), destGte5Series.Get(GetUtcTime(today, 0, 8, 0)));
			}
			if (i == 6)
			{
				Assert.AreEqual(GetUtcTime(today, 0, 8, 0, 0), aggregatorEq1.IntervalStart);
				AssertRecordNoTime(new TimeValue(0, TimeValueFlags.Incomplete), destEq1Series.Get(GetUtcTime(today, 0, 8, 0)));

				AssertRecordNoTime(new TimeValue(30 * 60, TimeValueFlags.Incomplete), destGte5Series.Get(GetUtcTime(today, 0, 8, 0)));
			}
			if (i == 7)
			{
				Assert.AreEqual(GetUtcTime(today, 0, 8, 0, 0), aggregatorEq1.IntervalStart);
				AssertRecordNoTime(new TimeValue(0, TimeValueFlags.Incomplete), destEq1Series.Get(GetUtcTime(today, 0, 8, 0)));

				AssertRecordNoTime(new TimeValue(30 * 60, TimeValueFlags.Incomplete), destGte5Series.Get(GetUtcTime(today, 0, 8, 0)));
			}
			if (i == 8)
			{
				Assert.AreEqual(GetUtcTime(today, 0, 8, 0, 0), aggregatorEq1.IntervalStart);
				AssertRecordNoTime(new TimeValue(0, TimeValueFlags.Incomplete), destEq1Series.Get(GetUtcTime(today, 0, 8, 0)));

				AssertRecordNoTime(new TimeValue(15 * 60, TimeValueFlags.Incomplete), destGte5Series.Get(GetUtcTime(today, 0, 8, 0)));
			}
			if (i == 9)
			{
				Assert.AreEqual(GetUtcTime(today, 0, 8, 0, 0), aggregatorEq1.IntervalStart);
				AssertRecordNoTime(new TimeValue(0, TimeValueFlags.Incomplete), destEq1Series.Get(GetUtcTime(today, 0, 8, 0)));

				AssertRecordNoTime(new TimeValue(15 * 60, TimeValueFlags.Incomplete), destGte5Series.Get(GetUtcTime(today, 0, 8, 0)));
			}
			if (i == 10)
			{
				Assert.AreEqual(GetUtcTime(today, 0, 9, 0, 0), aggregatorEq1.IntervalStart);
				AssertRecordNoTime(new TimeValue(0), destEq1Series.Get(GetUtcTime(today, 0, 8, 0)));
				AssertRecordNoTime(new TimeValue(0, TimeValueFlags.Incomplete), destEq1Series.Get(GetUtcTime(today, 0, 9, 0)));

				AssertRecordNoTime(new TimeValue(30 * 60), destGte5Series.Get(GetUtcTime(today, 0, 8, 0)));
				AssertRecordNoTime(new TimeValue(15 * 60, TimeValueFlags.Incomplete), destGte5Series.Get(GetUtcTime(today, 0, 9, 0)));
			}
			if (i == 11)
			{
				Assert.AreEqual(GetUtcTime(today, 0, 9, 0, 0), aggregatorEq1.IntervalStart);
				AssertRecordNoTime(new TimeValue(15 * 60, TimeValueFlags.Incomplete), destEq1Series.Get(GetUtcTime(today, 0, 9, 0)));

				AssertRecordNoTime(new TimeValue(15 * 60, TimeValueFlags.Incomplete), destGte5Series.Get(GetUtcTime(today, 0, 9, 0)));
			}
			if (i == 12)
			{
				Assert.AreEqual(GetUtcTime(today, 0, 13, 0, 0), aggregatorEq1.IntervalStart);
				AssertRecordNoTime(new TimeValue(15 * 60), destEq1Series.Get(GetUtcTime(today, 0, 9, 0)));
				AssertRecordNoTime(new TimeValue(0), destEq1Series.Get(GetUtcTime(today, 0, 10, 0)));
				AssertRecordNoTime(new TimeValue(0), destEq1Series.Get(GetUtcTime(today, 0, 11, 0)));
				AssertRecordNoTime(new TimeValue(0), destEq1Series.Get(GetUtcTime(today, 0, 12, 0)));
				AssertRecordNoTime(new TimeValue(0, TimeValueFlags.Incomplete), destEq1Series.Get(GetUtcTime(today, 0, 13, 0)));
				Assert.IsTrue(destEq1Series.Get(GetUtcTime(today, 0, 14, 0)).IsEmpty);

				AssertRecordNoTime(new TimeValue(45 * 60), destGte5Series.Get(GetUtcTime(today, 0, 9, 0)));
				AssertRecordNoTime(new TimeValue(60 * 60), destGte5Series.Get(GetUtcTime(today, 0, 10, 0)));
				AssertRecordNoTime(new TimeValue(60 * 60), destGte5Series.Get(GetUtcTime(today, 0, 11, 0)));
				AssertRecordNoTime(new TimeValue(60 * 60), destGte5Series.Get(GetUtcTime(today, 0, 12, 0)));
				AssertRecordNoTime(new TimeValue(30 * 60, TimeValueFlags.Incomplete), destGte5Series.Get(GetUtcTime(today, 0, 13, 0)));
				Assert.IsTrue(destGte5Series.Get(GetUtcTime(today, 0, 14, 0)).IsEmpty);
			}
			if (i == 13)
			{
				Assert.AreEqual(GetUtcTime(today, 0, 14, 0, 0), aggregatorEq1.IntervalStart);
				AssertRecordNoTime(new TimeValue(0), destEq1Series.Get(GetUtcTime(today, 0, 12, 0)));
				AssertRecordNoTime(new TimeValue(30 * 60), destEq1Series.Get(GetUtcTime(today, 0, 13, 0)));
				AssertRecordNoTime(new TimeValue(0, TimeValueFlags.Incomplete), destEq1Series.Get(GetUtcTime(today, 0, 14, 0)));

				AssertRecordNoTime(new TimeValue(60 * 60), destGte5Series.Get(GetUtcTime(today, 0, 12, 0)));
				AssertRecordNoTime(new TimeValue(30 * 60), destGte5Series.Get(GetUtcTime(today, 0, 13, 0)));
				AssertRecordNoTime(new TimeValue(0, TimeValueFlags.Incomplete), destGte5Series.Get(GetUtcTime(today, 0, 14, 0)));
			}
			if (i == 14)
			{
				Assert.AreEqual(GetUtcTime(today, 0, 10, 0, 0), aggregatorEq1.IntervalStart);
				AssertRecordNoTime(new TimeValue(48 * 60), destEq1Series.Get(GetUtcTime(today, 0, 10, 0)));
				AssertRecordNoTime(new TimeValue(60 * 60), destEq1Series.Get(GetUtcTime(today, 0, 11, 0)));
				AssertRecordNoTime(new TimeValue(60 * 60), destEq1Series.Get(GetUtcTime(today, 0, 12, 0)));
				AssertRecordNoTime(new TimeValue(60 * 60), destEq1Series.Get(GetUtcTime(today, 0, 13, 0)));

				AssertRecordNoTime(new TimeValue(12 * 60), destGte5Series.Get(GetUtcTime(today, 0, 10, 0)));
				AssertRecordNoTime(new TimeValue(0), destGte5Series.Get(GetUtcTime(today, 0, 11, 0)));
				AssertRecordNoTime(new TimeValue(0), destGte5Series.Get(GetUtcTime(today, 0, 12, 0)));
				AssertRecordNoTime(new TimeValue(0), destGte5Series.Get(GetUtcTime(today, 0, 13, 0)));
			}
			if (i == 15)
			{
				Assert.AreEqual(GetUtcTime(today, 0, 15, 0, 0), aggregatorEq1.IntervalStart);
				AssertRecordNoTime(new TimeValue(60 * 60), destEq1Series.Get(GetUtcTime(today, 0, 13, 0)));
				AssertRecordNoTime(new TimeValue(0), destEq1Series.Get(GetUtcTime(today, 0, 14, 0)));
				AssertRecordNoTime(new TimeValue(0, TimeValueFlags.Incomplete), destEq1Series.Get(GetUtcTime(today, 0, 15, 0)));

				AssertRecordNoTime(new TimeValue(0), destGte5Series.Get(GetUtcTime(today, 0, 13, 0)));
				AssertRecordNoTime(new TimeValue(60 * 60), destGte5Series.Get(GetUtcTime(today, 0, 14, 0)));
				AssertRecordNoTime(new TimeValue(45 * 60, TimeValueFlags.Incomplete), destGte5Series.Get(GetUtcTime(today, 0, 15, 0)));
			}
			if (i == 16)
			{
				// No change, value too old
				Assert.AreEqual(GetUtcTime(today, 0, 15, 0, 0), aggregatorEq1.IntervalStart);
				Assert.IsTrue(destEq1Series.Get(GetUtcTime(today, 0, 1, 0)).IsEmpty);
				Assert.IsTrue(destEq1Series.Get(GetUtcTime(today, 0, 5, 0)).IsEmpty);
				AssertRecordNoTime(new TimeValue(6 * 60), destEq1Series.Get(GetUtcTime(today, 0, 6, 0)));

				Assert.IsTrue(destGte5Series.Get(GetUtcTime(today, 0, 1, 0)).IsEmpty);
				Assert.IsTrue(destGte5Series.Get(GetUtcTime(today, 0, 5, 0)).IsEmpty);
				AssertRecordNoTime(new TimeValue(54 * 60), destGte5Series.Get(GetUtcTime(today, 0, 6, 0)));
			}
			if (i == 17)
			{
				// First intervals updated
				Assert.AreEqual(GetUtcTime(today, 0, 2, 0, 0), aggregatorEq1.IntervalStart);
				Assert.IsTrue(destEq1Series.Get(GetUtcTime(today, 0, 1, 0)).IsEmpty);
				AssertRecordNoTime(new TimeValue(0), destEq1Series.Get(GetUtcTime(today, 0, 2, 0)));
				AssertRecordNoTime(new TimeValue(0), destEq1Series.Get(GetUtcTime(today, 0, 3, 0)));
				AssertRecordNoTime(new TimeValue(0), destEq1Series.Get(GetUtcTime(today, 0, 4, 0)));
				AssertRecordNoTime(new TimeValue(0), destEq1Series.Get(GetUtcTime(today, 0, 5, 0)));
				AssertRecordNoTime(new TimeValue(6 * 60), destEq1Series.Get(GetUtcTime(today, 0, 6, 0)));

				Assert.IsTrue(destGte5Series.Get(GetUtcTime(today, 0, 1, 0)).IsEmpty);
				AssertRecordNoTime(new TimeValue(60 * 60), destGte5Series.Get(GetUtcTime(today, 0, 2, 0)));
				AssertRecordNoTime(new TimeValue(60 * 60), destGte5Series.Get(GetUtcTime(today, 0, 3, 0)));
				AssertRecordNoTime(new TimeValue(60 * 60), destGte5Series.Get(GetUtcTime(today, 0, 4, 0)));
				AssertRecordNoTime(new TimeValue(60 * 60), destGte5Series.Get(GetUtcTime(today, 0, 5, 0)));
				AssertRecordNoTime(new TimeValue(54 * 60), destGte5Series.Get(GetUtcTime(today, 0, 6, 0)));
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
			Length = Duration.Parse("P1D")
		};
		var today = DateTime.UtcNow.Date;
		TimeValue[] records = [
			new TimeValue(GetUtcTime(today, 0, 6, 0), 1),   // 0
			new TimeValue(GetUtcTime(today, 0, 6, 6), 1, TimeValueFlags.Missing),   // 1
			new TimeValue(GetUtcTime(today, 0, 6, 30), 1),   // 2
			new TimeValue(GetUtcTime(today, 0, 7, 30), 1),   // 3
			new TimeValue(GetUtcTime(today, 0, 8, 0), 1, TimeValueFlags.Missing),   // 4
			new TimeValue(GetUtcTime(today, 0, 8, 15), 1),   // 5
			new TimeValue(GetUtcTime(today, 0, 8, 45), 1, TimeValueFlags.Missing),   // 6
			new TimeValue(GetUtcTime(today, 0, 10, 15), 1),   // 7
		];

		using var sourceSeries = new FlexibleTimeSeries(tempDir.FullName, "src_", sourceConfig);
		using var destSeries = new FixedTimeSeries(tempDir.FullName, destConfig.Interval.ToString(), destConfig);

		using var aggregator = new DurationAggregator(sourceSeries, destSeries, [(1, 1)]);
		aggregator.Initialize();

		for (int i = 0; i < records.Length; i++)
		{
			sourceSeries.AddOrUpdate(records[i]);

			if (i == 0)
			{
				Assert.AreEqual(GetUtcTime(today, 0, 6, 0), aggregator.IntervalStart);
				AssertRecordNoTime(new TimeValue(0, TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 6, 0)));
			}
			if (i == 1)
			{
				Assert.AreEqual(GetUtcTime(today, 0, 6, 0), aggregator.IntervalStart);
				AssertRecordNoTime(new TimeValue(6 * 60, TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 6, 0)));
			}
			if (i == 2)
			{
				Assert.AreEqual(GetUtcTime(today, 0, 6, 0), aggregator.IntervalStart);
				AssertRecordNoTime(new TimeValue(6 * 60, TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 6, 0)));
			}
			if (i == 3)
			{
				Assert.AreEqual(GetUtcTime(today, 0, 7, 0), aggregator.IntervalStart);
				AssertRecordNoTime(new TimeValue(36 * 60), destSeries.Get(GetUtcTime(today, 0, 6, 0)));
				AssertRecordNoTime(new TimeValue(30 * 60, TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 7, 0)));
			}
			if (i == 4)
			{
				Assert.AreEqual(GetUtcTime(today, 0, 8, 0), aggregator.IntervalStart);
				AssertRecordNoTime(new TimeValue(60 * 60), destSeries.Get(GetUtcTime(today, 0, 7, 0)));
				Assert.IsTrue(destSeries.Get(GetUtcTime(today, 0, 8, 0)).IsEmpty);
			}
			if (i == 5)
			{
				Assert.AreEqual(GetUtcTime(today, 0, 8, 0), aggregator.IntervalStart);
				AssertRecordNoTime(new TimeValue(0, TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 8, 0)));
			}
			if (i == 6)
			{
				Assert.AreEqual(GetUtcTime(today, 0, 8, 0), aggregator.IntervalStart);
				AssertRecordNoTime(new TimeValue(30 * 60, TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 8, 0)));
			}
			if (i == 7)
			{
				Assert.AreEqual(GetUtcTime(today, 0, 10, 0), aggregator.IntervalStart);
				AssertRecordNoTime(new TimeValue(30 * 60), destSeries.Get(GetUtcTime(today, 0, 8, 0)));
				Assert.IsTrue(destSeries.Get(GetUtcTime(today, 0, 9, 0)).IsEmpty);
				AssertRecordNoTime(new TimeValue(0, TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 10, 0)));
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
			Length = Duration.Parse("P1D")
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

		using var aggregator = new DurationAggregator(sourceSeries, destSeries, [(1, 1)]);
		aggregator.Initialize();

		for (int i = 0; i < records.Length; i++)
		{
			sourceSeries.AddOrUpdate(records[i]);

			// NOTE: Flags are not preserved by the DurationAggregator because its result is not the
			// source values but the source times and the flags only apply to the values and not the
			// times.
			if (i == 0)
			{
				AssertRecordNoTime(new TimeValue(0, TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 6, 0)));
			}
			if (i == 1)
			{
				AssertRecordNoTime(new TimeValue(6 * 60, TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 6, 0)));
			}
			if (i == 2)
			{
				AssertRecordNoTime(new TimeValue(12 * 60, TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 6, 0)));
			}
			if (i == 3)
			{
				AssertRecordNoTime(new TimeValue(12 * 60, TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 6, 0)));
			}
			if (i == 4)
			{
				AssertRecordNoTime(new TimeValue(27 * 60, TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 6, 0)));
			}
			if (i == 5)
			{
				AssertRecordNoTime(new TimeValue(42 * 60), destSeries.Get(GetUtcTime(today, 0, 6, 0)));
				AssertRecordNoTime(new TimeValue(10 * 60, TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 7, 0)));
			}
			if (i == 6)
			{
				AssertRecordNoTime(new TimeValue(20 * 60, TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 7, 0)));
			}
			if (i == 7)
			{
				AssertRecordNoTime(new TimeValue(30 * 60, TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 7, 0)));
			}
			if (i == 8)
			{
				AssertRecordNoTime(new TimeValue(60 * 60), destSeries.Get(GetUtcTime(today, 0, 7, 0)));
				AssertRecordNoTime(new TimeValue(0, TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 8, 0)));
			}
			if (i == 9)
			{
				AssertRecordNoTime(new TimeValue(10 * 60, TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 8, 0)));
			}
			if (i == 10)
			{
				AssertRecordNoTime(new TimeValue(60 * 60), destSeries.Get(GetUtcTime(today, 0, 8, 0)));
				AssertRecordNoTime(new TimeValue(60 * 60), destSeries.Get(GetUtcTime(today, 0, 9, 0)));
				AssertRecordNoTime(new TimeValue(15 * 60, TimeValueFlags.Incomplete), destSeries.Get(GetUtcTime(today, 0, 10, 0)));
			}
		}
	}
}
