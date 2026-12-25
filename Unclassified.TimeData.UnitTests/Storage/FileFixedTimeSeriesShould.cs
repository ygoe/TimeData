using System.Globalization;
using Unclassified.TimeData.Storage;

namespace Unclassified.TimeData.UnitTests.Storage;

/// <summary>
/// Tests the fixed-grid ring buffer file of <see cref="FileFixedTimeSeries"/>.
/// </summary>
[TestClass]
public class FileFixedTimeSeriesShould
{
	private static readonly TimeZoneInfo berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");

	/// <summary>
	/// Checks that records and the config are read back from the file by a new instance, and
	/// aligned times without a record or unaligned times read as empty.
	/// </summary>
	[TestMethod]
	public void WriteAndReadSimple()
	{
		using var tempDir = new TempDirectory();
		var config = new TimeSeriesConfig()
		{
			Interval = Duration.Parse("PT15M"),
			Length = Duration.Parse("P1D")
		};
		TimeValue[] records = [
			new TimeValue(new DateTime(2024, 1, 1, 6, 0, 0, DateTimeKind.Utc), 12.3),
			new TimeValue(new DateTime(2024, 1, 1, 6, 15, 0, DateTimeKind.Utc), 3000),
			new TimeValue(new DateTime(2024, 1, 1, 20, 45, 0, DateTimeKind.Utc), 0.01),
		];

		using (var series = new FileFixedTimeSeries(tempDir.FullName, "test", config))
		{
			foreach (var record in records)
			{
				series.AddOrUpdate(record);
			}
		}

		Assert.IsTrue(File.Exists(Path.Combine(tempDir.FullName, "test.db")));

		using (var series = new FileFixedTimeSeries(tempDir.FullName, "test", config))
		{
			Assert.AreEqual(TimeSeriesStorageType.Float64, series.Config.StorageType);
			Assert.AreEqual(Duration.Parse("PT15M"), series.Config.Interval);
			Assert.AreEqual(Duration.Parse("P1D"), series.Config.Length);
			Assert.IsFalse(series.Config.HasMinMaxValues);
			Assert.AreEqual(records[2].Time, series.EndTime);
			Assert.IsTrue(series.UseUniversalTime);

			TestHelper.AssertRecord(records[0], series.Get(records[0].Time));
			TestHelper.AssertRecord(records[1], series.Get(records[1].Time));
			TestHelper.AssertRecord(records[2], series.Get(records[2].Time));

			// Try to read not-existent aligned time
			TestHelper.AssertRecord(TimeValue.Empty, series.Get(new DateTime(2024, 1, 1, 20, 0, 0)));
			// Try to read unaligned time
			TestHelper.AssertRecord(TimeValue.Empty, series.Get(new DateTime(2024, 1, 1, 20, 1, 0)));
		}
	}

	/// <summary>
	/// Checks that a monthly series stores its records at the local month starts of its time zone
	/// and reads them back by a new instance.
	/// </summary>
	[TestMethod]
	public void WriteAndReadMonthInterval()
	{
		using var tempDir = new TempDirectory();
		var config = new TimeSeriesConfig()
		{
			Interval = Duration.Parse("P1M"),
			Length = Duration.Parse("P1Y"),
			TimeZone = berlin
		};
		// Local month starts in Berlin, at UTC+1 in winter
		TimeValue[] records = [
			new TimeValue(new DateTime(2024, 1, 1), 12.3),
			new TimeValue(new DateTime(2024, 2, 1), 3000),
			new TimeValue(new DateTime(2024, 3, 1), 0.01),
		];
		TimeValue[] expectedRecords = [
			new TimeValue(new DateTime(2023, 12, 31, 23, 0, 0, DateTimeKind.Utc), 12.3),
			new TimeValue(new DateTime(2024, 1, 31, 23, 0, 0, DateTimeKind.Utc), 3000),
			new TimeValue(new DateTime(2024, 2, 29, 23, 0, 0, DateTimeKind.Utc), 0.01),
		];

		using (var series = new FileFixedTimeSeries(tempDir.FullName, "test", config))
		{
			foreach (var record in records)
			{
				series.AddOrUpdate(record);
			}
		}

		using (var series = new FileFixedTimeSeries(tempDir.FullName, "test", config))
		{
			Assert.AreEqual(Duration.Parse("P1M"), series.Config.Interval);
			Assert.AreEqual(Duration.Parse("P1Y"), series.Config.Length);
			Assert.AreEqual(records[2].Time, series.EndTime);

			TestHelper.AssertRecords(
				expectedRecords,
				series.GetRange(DateTime.MinValue, DateTime.MaxValue).ToArray());
			TestHelper.AssertRecord(expectedRecords[1], series.Get(records[1].Time));
		}
	}

	/// <summary>
	/// Checks that a length of one month with an hourly interval has slots for 31 days and returns
	/// only the records within the calendar month before the latest one.
	/// </summary>
	[TestMethod]
	public void WriteAndReadLengthInMonthsWithIntervalInHours()
	{
		using var tempDir = new TempDirectory();
		var config = new TimeSeriesConfig()
		{
			Interval = Duration.Parse("PT1H"),
			Length = Duration.Parse("P1M")
		};
		TimeValue[] records = [
			new TimeValue(new DateTime(2025, 2, 28, 23, 0, 0, DateTimeKind.Utc), 1),
			new TimeValue(new DateTime(2025, 3, 1, 0, 0, 0, DateTimeKind.Utc), 2),
			new TimeValue(new DateTime(2025, 3, 31, 23, 0, 0, DateTimeKind.Utc), 3),
		];

		using (var series = new FileFixedTimeSeries(tempDir.FullName, "test", config))
		{
			foreach (var record in records)
			{
				series.AddOrUpdate(record);
			}
		}

		using (var series = new FileFixedTimeSeries(tempDir.FullName, "test", config))
		{
			Assert.AreEqual(Duration.Parse("P1M"), series.Config.Length);
			Assert.AreEqual(744, series.MaxRecordCount);
			TestHelper.AssertRecords(
				[records[1], records[2]],
				series.GetRange(DateTime.MinValue, DateTime.MaxValue).ToArray());
		}
	}

	/// <summary>
	/// Checks that a deleted record stays deleted for a new instance, while the other records
	/// remain.
	/// </summary>
	[TestMethod]
	public void DeleteRecord()
	{
		using var tempDir = new TempDirectory();
		var config = new TimeSeriesConfig()
		{
			Interval = Duration.Parse("PT15M"),
			Length = Duration.Parse("P1D")
		};
		TimeValue[] records = [
			new TimeValue(new DateTime(2024, 1, 1, 6, 0, 0, DateTimeKind.Utc), 12.3),
			new TimeValue(new DateTime(2024, 1, 1, 6, 15, 0, DateTimeKind.Utc), 3000),
			TimeValue.EmptyFor(new DateTime(2024, 1, 1, 6, 15, 0, DateTimeKind.Utc)),
			new TimeValue(new DateTime(2024, 1, 1, 20, 45, 0, DateTimeKind.Utc), 0.01),
		];

		using (var series = new FileFixedTimeSeries(tempDir.FullName, "test", config))
		{
			foreach (var record in records)
			{
				series.AddOrUpdate(record);
			}
		}

		Assert.IsTrue(File.Exists(Path.Combine(tempDir.FullName, "test.db")));

		using (var series = new FileFixedTimeSeries(tempDir.FullName, "test", config))
		{
			TestHelper.AssertRecord(records[0], series.Get(records[0].Time));
			TestHelper.AssertRecord(TimeValue.Empty, series.Get(records[1].Time));
			TestHelper.AssertRecord(records[3], series.Get(records[3].Time));

			TestHelper.AssertRecord(TimeValue.Empty, series.Get(new DateTime(2024, 1, 1, 20, 0, 0)));
		}
	}

	/// <summary>
	/// Checks that records with min/max values are read back unchanged for every storage type.
	/// </summary>
	[TestMethod]
	[DataRow(TimeSeriesStorageType.Int8)]
	[DataRow(TimeSeriesStorageType.Int16)]
	[DataRow(TimeSeriesStorageType.Int32)]
	[DataRow(TimeSeriesStorageType.Float16)]
	[DataRow(TimeSeriesStorageType.Float32)]
	[DataRow(TimeSeriesStorageType.Float64)]
	public void WriteAndReadWithMinMax(TimeSeriesStorageType storageType)
	{
		using var tempDir = new TempDirectory();
		var config = new TimeSeriesConfig()
		{
			StorageType = storageType,
			Interval = Duration.Parse("PT5M"),
			Length = Duration.Parse("PT1H"),
			HasMinMaxValues = true
		};
		TimeValue[] records = [
			new TimeValue(new DateTime(2024, 1, 1, 6, 0, 0, DateTimeKind.Utc), 12, 10, 16),
			new TimeValue(new DateTime(2024, 1, 1, 6, 15, 0, DateTimeKind.Utc), 34, 31, 35),
		];

		using var series = new FileFixedTimeSeries(tempDir.FullName, "test", config);

		Assert.AreEqual(storageType, series.Config.StorageType);
		Assert.AreEqual(1, series.Config.StorageFactor);
		Assert.AreEqual(Duration.Parse("PT5M"), series.Config.Interval);
		Assert.AreEqual(Duration.Parse("PT1H"), series.Config.Length);
		Assert.IsTrue(series.Config.HasMinMaxValues);

		foreach (var record in records)
		{
			series.AddOrUpdate(record);
		}

		TestHelper.AssertRecordWithMinMax(records[0], series.Get(records[0].Time));
		TestHelper.AssertRecordWithMinMax(records[1], series.Get(records[1].Time));
	}

	/// <summary>
	/// Checks that records are read back with their ratings and quality flags.
	/// </summary>
	[TestMethod]
	public void WriteAndReadWithFlags()
	{
		using var tempDir = new TempDirectory();
		var config = new TimeSeriesConfig()
		{
			StorageType = TimeSeriesStorageType.Int16,
			Interval = Duration.Parse("PT5M"),
			Length = Duration.Parse("PT1H")
		};
		TimeValue[] records = [
			new TimeValue(
				new DateTime(2024, 1, 1, 6, 0, 0, DateTimeKind.Utc),
				12,
				TimeValueFlags.Good),
			new TimeValue(
				new DateTime(2024, 1, 1, 6, 15, 0, DateTimeKind.Utc),
				34,
				TimeValueFlags.Error | TimeValueFlags.Implausible),
			new TimeValue(
				new DateTime(2024, 1, 1, 6, 20, 0, DateTimeKind.Utc),
				56,
				TimeValueFlags.Incomplete),
		];

		using var series = new FileFixedTimeSeries(tempDir.FullName, "test", config);

		foreach (var record in records)
		{
			series.AddOrUpdate(record);
		}

		TestHelper.AssertRecord(records[0], series.Get(records[0].Time));
		TestHelper.AssertRecord(records[1], series.Get(records[1].Time));
		TestHelper.AssertRecord(records[2], series.Get(records[2].Time));

		Assert.AreNotEqual(new TimeValue(new DateTime(2024, 1, 1, 6, 20, 0), 56), series.Get(records[2].Time));
	}

	/// <summary>
	/// Checks that GetRange returns the records within the given times, both included, for the
	/// whole series, its start, its end and its middle.
	/// </summary>
	[TestMethod]
	public void WriteAndReadRange()
	{
		using var tempDir = new TempDirectory();
		var config = new TimeSeriesConfig()
		{
			StorageType = TimeSeriesStorageType.Int16,
			Interval = Duration.Parse("PT5M"),
			Length = Duration.Parse("PT1H")
		};
		TimeValue[] records = [
			new TimeValue(new DateTime(2024, 1, 1, 6, 0, 0, DateTimeKind.Utc), 11),
			new TimeValue(new DateTime(2024, 1, 1, 6, 5, 0, DateTimeKind.Utc), 22),
			new TimeValue(new DateTime(2024, 1, 1, 6, 10, 0, DateTimeKind.Utc), 33),
			new TimeValue(new DateTime(2024, 1, 1, 6, 15, 0, DateTimeKind.Utc), 44),
			new TimeValue(new DateTime(2024, 1, 1, 6, 30, 0, DateTimeKind.Utc), 55),
			new TimeValue(new DateTime(2024, 1, 1, 6, 40, 0, DateTimeKind.Utc), 66),
		];

		using var series = new FileFixedTimeSeries(tempDir.FullName, "test", config);

		foreach (var record in records)
		{
			series.AddOrUpdate(record);
		}

		// Read full range
		var readRecords = series.GetRange(DateTime.MinValue, DateTime.MaxValue).ToArray();

		Assert.HasCount(records.Length, readRecords);
		TestHelper.AssertRecords(records, readRecords);

		// Read full range
		readRecords = series.GetRange(
			new DateTime(2024, 1, 1, 5, 0, 0, DateTimeKind.Utc),
			new DateTime(2024, 1, 1, 7, 0, 0, DateTimeKind.Utc)).ToArray();

		Assert.HasCount(records.Length, readRecords);
		TestHelper.AssertRecords(records, readRecords);

		// Read start
		readRecords = series.GetRange(
			new DateTime(2024, 1, 1, 5, 0, 0, DateTimeKind.Utc),
			new DateTime(2024, 1, 1, 6, 15, 0, DateTimeKind.Utc)).ToArray();

		Assert.HasCount(4, readRecords);
		TestHelper.AssertRecords(records[..4], readRecords);

		// Read end
		readRecords = series.GetRange(
			new DateTime(2024, 1, 1, 6, 30, 0, DateTimeKind.Utc),
			new DateTime(2024, 1, 1, 7, 0, 0, DateTimeKind.Utc)).ToArray();

		Assert.HasCount(2, readRecords);
		TestHelper.AssertRecords(records[4..], readRecords);

		// Read middle
		readRecords = series.GetRange(
			new DateTime(2024, 1, 1, 6, 10, 0, DateTimeKind.Utc),
			new DateTime(2024, 1, 1, 6, 30, 0, DateTimeKind.Utc)).ToArray();

		Assert.HasCount(3, readRecords);
		TestHelper.AssertRecords(records[2..5], readRecords);
	}

	/// <summary>
	/// Checks that GetRange returns the latest value of a replaced record and leaves out a deleted
	/// one.
	/// </summary>
	[TestMethod]
	public void WriteAndReadRangeWithOverwrite()
	{
		using var tempDir = new TempDirectory();
		var config = new TimeSeriesConfig()
		{
			StorageType = TimeSeriesStorageType.Int16,
			Interval = Duration.Parse("PT5M"),
			Length = Duration.Parse("PT1H")
		};
		TimeValue[] records = [
			new TimeValue(new DateTime(2024, 1, 1, 6, 0, 0, DateTimeKind.Utc), 11),
			new TimeValue(new DateTime(2024, 1, 1, 6, 5, 0, DateTimeKind.Utc), 22),
			new TimeValue(new DateTime(2024, 1, 1, 6, 10, 0, DateTimeKind.Utc), 33),
			new TimeValue(new DateTime(2024, 1, 1, 6, 5, 0, DateTimeKind.Utc), 44),
			new TimeValue(new DateTime(2024, 1, 1, 6, 10, 0, DateTimeKind.Utc), 0, TimeValueFlags.EmptyRecord),
			new TimeValue(new DateTime(2024, 1, 1, 6, 40, 0, DateTimeKind.Utc), 66),
		];

		using var series = new FileFixedTimeSeries(tempDir.FullName, "test", config);

		foreach (var record in records)
		{
			series.AddOrUpdate(record);
		}

		var readRecords = series.GetRange(
			new DateTime(2024, 1, 1, 5, 0, 0, DateTimeKind.Utc),
			new DateTime(2024, 1, 1, 7, 0, 0, DateTimeKind.Utc)).ToArray();

		Assert.HasCount(3, readRecords);
		TestHelper.AssertRecords([
			records[0],
			records[3],
			records[5]
		], readRecords);
	}

	/// <summary>
	/// Checks that a record past the end of the ring buffer moves the window forward and erases the
	/// records that fall out of it, while an earlier record within the window does not move it.
	/// </summary>
	[TestMethod]
	public void WriteAndReadWithOverflow()
	{
		using var tempDir = new TempDirectory();
		var config = new TimeSeriesConfig()
		{
			StorageType = TimeSeriesStorageType.Int8,
			Interval = Duration.Parse("PT5M"),
			Length = Duration.Parse("PT1H")
		};
		TimeValue[] records = [
			new TimeValue(new DateTime(2024, 1, 1, 6, 0, 0, DateTimeKind.Utc), 12),
			new TimeValue(new DateTime(2024, 1, 1, 6, 55, 0, DateTimeKind.Utc), 34),
			new TimeValue(new DateTime(2024, 1, 1, 7, 0, 0, DateTimeKind.Utc), 56),
			new TimeValue(new DateTime(2024, 1, 1, 6, 45, 0, DateTimeKind.Utc), 40),
			new TimeValue(new DateTime(2024, 1, 1, 9, 30, 0, DateTimeKind.Utc), 78),
		];

		using var series = new FileFixedTimeSeries(tempDir.FullName, "test", config);

		Assert.AreEqual(TimeSeriesStorageType.Int8, series.Config.StorageType);
		Assert.AreEqual(1, series.Config.StorageFactor);
		Assert.AreEqual(Duration.Parse("PT5M"), series.Config.Interval);
		Assert.AreEqual(Duration.Parse("PT1H"), series.Config.Length);
		Assert.IsFalse(series.Config.HasMinMaxValues);

		series.AddOrUpdate(records[0]);

		Assert.AreEqual(records[0].Time, series.EndTime);
		TestHelper.AssertRecord(records[0], series.Get(records[0].Time));

		series.AddOrUpdate(records[1]);

		Assert.AreEqual(records[1].Time, series.EndTime);
		TestHelper.AssertRecord(records[0], series.Get(records[0].Time));
		TestHelper.AssertRecord(records[1], series.Get(records[1].Time));

		series.AddOrUpdate(records[2]);

		Assert.AreEqual(records[2].Time, series.EndTime);
		TestHelper.AssertRecord(TimeValue.Empty, series.Get(records[0].Time));
		TestHelper.AssertRecord(records[1], series.Get(records[1].Time));
		TestHelper.AssertRecord(records[2], series.Get(records[2].Time));

		series.AddOrUpdate(records[3]);

		Assert.AreEqual(records[2].Time, series.EndTime);
		TestHelper.AssertRecord(TimeValue.Empty, series.Get(records[0].Time));
		TestHelper.AssertRecord(records[1], series.Get(records[1].Time));
		TestHelper.AssertRecord(records[2], series.Get(records[2].Time));
		TestHelper.AssertRecord(records[3], series.Get(records[3].Time));

		series.AddOrUpdate(records[4]);

		Assert.AreEqual(records[4].Time, series.EndTime);
		TestHelper.AssertRecord(TimeValue.Empty, series.Get(records[0].Time));
		TestHelper.AssertRecord(TimeValue.Empty, series.Get(records[1].Time));
		TestHelper.AssertRecord(TimeValue.Empty, series.Get(records[2].Time));
		TestHelper.AssertRecord(TimeValue.Empty, series.Get(records[3].Time));
		TestHelper.AssertRecord(records[4], series.Get(records[4].Time));
	}

	/// <summary>
	/// Checks that a record added before the stored one is read back by GetRange in ascending order.
	/// </summary>
	[TestMethod]
	public void WriteAndReadReversed()
	{
		using var tempDir = new TempDirectory();
		var config = new TimeSeriesConfig()
		{
			StorageType = TimeSeriesStorageType.Int8,
			Interval = Duration.Parse("PT5M"),
			Length = Duration.Parse("PT1H")
		};
		TimeValue[] records = [
			new TimeValue(new DateTime(2024, 1, 1, 6, 30, 0, DateTimeKind.Utc), 12),
			new TimeValue(new DateTime(2024, 1, 1, 6, 0, 0, DateTimeKind.Utc), 34),
		];

		using var series = new FileFixedTimeSeries(tempDir.FullName, "test", config);

		var readRecords = series.GetRange(
			new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc),
			new DateTime(2024, 1, 1, 23, 0, 0, DateTimeKind.Utc)).ToArray();

		Assert.IsEmpty(readRecords);

		series.AddOrUpdate(records[0]);

		readRecords = series.GetRange(
			new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc),
			new DateTime(2024, 1, 1, 23, 0, 0, DateTimeKind.Utc)).ToArray();

		Assert.HasCount(1, readRecords);
		TestHelper.AssertRecord(records[0], readRecords[0]);

		series.AddOrUpdate(records[1]);

		readRecords = series.GetRange(
			new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc),
			new DateTime(2024, 1, 1, 23, 0, 0, DateTimeKind.Utc)).ToArray();

		Assert.HasCount(2, readRecords);
		TestHelper.AssertRecord(records[0], readRecords[1]);
		TestHelper.AssertRecord(records[1], readRecords[0]);
	}

	/// <summary>
	/// Checks that GetRange returns the records that remain in the ring buffer after it wrapped
	/// around, in ascending order.
	/// </summary>
	[TestMethod]
	public void WriteAndReadRangeWithOverflow()
	{
		using var tempDir = new TempDirectory();
		var config = new TimeSeriesConfig()
		{
			StorageType = TimeSeriesStorageType.Int8,
			Interval = Duration.Parse("PT5M"),
			Length = Duration.Parse("PT1H")
		};
		TimeValue[] records = [
			new TimeValue(new DateTime(2024, 1, 1, 6, 0, 0, DateTimeKind.Utc), 12),
			new TimeValue(new DateTime(2024, 1, 1, 6, 55, 0, DateTimeKind.Utc), 34),
			new TimeValue(new DateTime(2024, 1, 1, 7, 0, 0, DateTimeKind.Utc), 56),
			new TimeValue(new DateTime(2024, 1, 1, 6, 45, 0, DateTimeKind.Utc), 40),
			new TimeValue(new DateTime(2024, 1, 1, 7, 30, 0, DateTimeKind.Utc), 78),
		];

		using var series = new FileFixedTimeSeries(tempDir.FullName, "test", config);

		foreach (var record in records)
		{
			series.AddOrUpdate(record);
		}

		var readRecords = series.GetRange(
			new DateTime(2024, 1, 1, 5, 0, 0, DateTimeKind.Utc),
			new DateTime(2024, 1, 1, 8, 0, 0, DateTimeKind.Utc)).ToArray();

		Assert.HasCount(records.Length - 1, readRecords);
		TestHelper.AssertRecords([.. records[1..].OrderBy(r => r.Time)], readRecords);
	}

	/// <summary>
	/// Checks that GetLatest returns up to the given number of records at or before a time, in
	/// ascending order.
	/// </summary>
	[TestMethod]
	public void WriteAndReadLatest()
	{
		using var tempDir = new TempDirectory();
		var config = new TimeSeriesConfig()
		{
			StorageType = TimeSeriesStorageType.Int16,
			Interval = Duration.Parse("PT5M"),
			Length = Duration.Parse("PT1H")
		};
		TimeValue[] records = [
			new TimeValue(new DateTime(2024, 1, 1, 6, 0, 0, DateTimeKind.Utc), 11),
			new TimeValue(new DateTime(2024, 1, 1, 6, 5, 0, DateTimeKind.Utc), 22),
			new TimeValue(new DateTime(2024, 1, 1, 6, 10, 0, DateTimeKind.Utc), 33),
			new TimeValue(new DateTime(2024, 1, 1, 6, 15, 0, DateTimeKind.Utc), 44),
			new TimeValue(new DateTime(2024, 1, 1, 6, 30, 0, DateTimeKind.Utc), 55),
			new TimeValue(new DateTime(2024, 1, 1, 6, 40, 0, DateTimeKind.Utc), 66),
		];

		using var series = new FileFixedTimeSeries(tempDir.FullName, "test", config);

		foreach (var record in records)
		{
			series.AddOrUpdate(record);
		}

		var readRecords = series.GetLatest(new DateTime(2024, 1, 1, 6, 0, 0, DateTimeKind.Utc), 3).ToArray();

		Assert.HasCount(1, readRecords);
		TestHelper.AssertRecords([records[0]], readRecords);

		readRecords = series.GetLatest(new DateTime(2024, 1, 1, 6, 2, 30, DateTimeKind.Utc), 1).ToArray();

		Assert.HasCount(1, readRecords);
		TestHelper.AssertRecords([records[0]], readRecords);

		readRecords = series.GetLatest(new DateTime(2024, 1, 1, 6, 5, 0, DateTimeKind.Utc), 1).ToArray();

		Assert.HasCount(1, readRecords);
		TestHelper.AssertRecords([records[1]], readRecords);

		readRecords = series.GetLatest(new DateTime(2024, 1, 2, 0, 0, 0, DateTimeKind.Utc), 2).ToArray();

		Assert.HasCount(2, readRecords);
		TestHelper.AssertRecords([records[4], records[5]], readRecords);

		readRecords = series.GetLatest(new DateTime(2024, 1, 1, 3, 0, 0, DateTimeKind.Utc), 1).ToArray();

		Assert.IsEmpty(readRecords);

		readRecords = series.GetLatest(DateTime.MinValue, 1).ToArray();

		Assert.IsEmpty(readRecords);

		readRecords = series.GetLatest(DateTime.MaxValue, 1).ToArray();

		Assert.HasCount(1, readRecords);
		TestHelper.AssertRecords([records[5]], readRecords);

		readRecords = series.GetLatest(DateTime.MaxValue, 0).ToArray();

		Assert.IsEmpty(readRecords);
	}

	/// <summary>
	/// Checks that GetLatest returns no record from a file without records.
	/// </summary>
	[TestMethod]
	public void GetLatestFromEmptyFile()
	{
		using var tempDir = new TempDirectory();
		var config = new TimeSeriesConfig()
		{
			Interval = Duration.Parse("PT5M"),
			Length = Duration.Parse("P1D")
		};

		using var series = new FileFixedTimeSeries(tempDir.FullName, "test", config);

		var readRecords = series.GetLatest(DateTime.MinValue, 1).ToArray();

		Assert.IsEmpty(readRecords);

		readRecords = series.GetLatest(DateTime.MaxValue, 1).ToArray();

		Assert.IsEmpty(readRecords);
	}

	/// <summary>
	/// Checks that GetFirst returns up to the given number of records at or after a time, in
	/// ascending order.
	/// </summary>
	[TestMethod]
	public void WriteAndReadFirst()
	{
		using var tempDir = new TempDirectory();
		var config = new TimeSeriesConfig()
		{
			StorageType = TimeSeriesStorageType.Int16,
			Interval = Duration.Parse("PT5M"),
			Length = Duration.Parse("PT1H")
		};
		TimeValue[] records = [
			new TimeValue(new DateTime(2024, 1, 1, 6, 0, 0, DateTimeKind.Utc), 11),
			new TimeValue(new DateTime(2024, 1, 1, 6, 5, 0, DateTimeKind.Utc), 22),
			new TimeValue(new DateTime(2024, 1, 1, 6, 10, 0, DateTimeKind.Utc), 33),
			new TimeValue(new DateTime(2024, 1, 1, 6, 15, 0, DateTimeKind.Utc), 44),
			new TimeValue(new DateTime(2024, 1, 1, 6, 30, 0, DateTimeKind.Utc), 55),
			new TimeValue(new DateTime(2024, 1, 1, 6, 40, 0, DateTimeKind.Utc), 66),
		];

		using var series = new FileFixedTimeSeries(tempDir.FullName, "test", config);

		foreach (var record in records)
		{
			series.AddOrUpdate(record);
		}

		var readRecords = series.GetFirst(new DateTime(2024, 1, 1, 3, 0, 0, DateTimeKind.Utc), 1).ToArray();

		Assert.HasCount(1, readRecords);
		TestHelper.AssertRecords([records[0]], readRecords);

		readRecords = series.GetFirst(new DateTime(2024, 1, 1, 6, 0, 0, DateTimeKind.Utc), 1).ToArray();

		Assert.HasCount(1, readRecords);
		TestHelper.AssertRecords([records[0]], readRecords);

		readRecords = series.GetFirst(new DateTime(2024, 1, 1, 6, 2, 30, DateTimeKind.Utc), 3).ToArray();

		Assert.HasCount(3, readRecords);
		TestHelper.AssertRecords([records[1], records[2], records[3]], readRecords);

		readRecords = series.GetFirst(new DateTime(2024, 1, 1, 6, 5, 0, DateTimeKind.Utc), 1).ToArray();

		Assert.HasCount(1, readRecords);
		TestHelper.AssertRecords([records[1]], readRecords);

		readRecords = series.GetFirst(new DateTime(2024, 1, 2, 0, 0, 0, DateTimeKind.Utc), 2).ToArray();

		Assert.IsEmpty(readRecords);

		readRecords = series.GetFirst(DateTime.MaxValue, 1).ToArray();

		Assert.IsEmpty(readRecords);

		readRecords = series.GetFirst(DateTime.MinValue, 1).ToArray();

		Assert.HasCount(1, readRecords);
		TestHelper.AssertRecords([records[0]], readRecords);

		readRecords = series.GetFirst(DateTime.MinValue, 0).ToArray();

		Assert.IsEmpty(readRecords);
	}

	/// <summary>
	/// Checks that GetFirst returns no record from a file without records.
	/// </summary>
	[TestMethod]
	public void GetFirstFromEmptyFile()
	{
		using var tempDir = new TempDirectory();
		var config = new TimeSeriesConfig()
		{
			Interval = Duration.Parse("PT5M"),
			Length = Duration.Parse("P1D")
		};

		using var series = new FileFixedTimeSeries(tempDir.FullName, "test", config);

		var readRecords = series.GetFirst(DateTime.MinValue, 1).ToArray();

		Assert.IsEmpty(readRecords);

		readRecords = series.GetFirst(DateTime.MaxValue, 1).ToArray();

		Assert.IsEmpty(readRecords);
	}

	/// <summary>
	/// Checks that IsDisposed is set only after Dispose.
	/// </summary>
	[TestMethod]
	public void ReportDisposedState()
	{
		using var tempDir = new TempDirectory();
		var config = new TimeSeriesConfig()
		{
			StorageType = TimeSeriesStorageType.Int8,
			Interval = Duration.Parse("PT15M"),
			Length = Duration.Parse("P1D")
		};
		var series = new FileFixedTimeSeries(tempDir.FullName, "test", config);

		Assert.IsFalse(series.IsDisposed);

		series.Dispose();

		Assert.IsTrue(series.IsDisposed);
	}

	/// <summary>
	/// Checks that a value is stored rounded to the precision of the storage type and factor, and
	/// clamped to the range of an integer type.
	/// </summary>
	[TestMethod]
	[DataRow(TimeSeriesStorageType.Int16, 0.1, 22, 20)]
	[DataRow(TimeSeriesStorageType.Int16, 100, 5.123456, 5.12)]
	[DataRow(TimeSeriesStorageType.Int16, 10, -5.123456, -5.1)]
	[DataRow(TimeSeriesStorageType.Int32, 10000, 5.123456, 5.1235)]
	// A midpoint is rounded to the even value
	[DataRow(TimeSeriesStorageType.Int16, 1, 2.5, 2)]
	[DataRow(TimeSeriesStorageType.Int16, 1, 3.5, 4)]
	[DataRow(TimeSeriesStorageType.Int16, 1, -2.5, -2)]
	// The nearest half-precision value, with a step of 1/256 between 4 and 8
	[DataRow(TimeSeriesStorageType.Float16, 1, 5.123456, 5.125)]
	[DataRow(TimeSeriesStorageType.Int8, 1, 100000, sbyte.MaxValue)]
	[DataRow(TimeSeriesStorageType.Int8, 1, -100000, sbyte.MinValue)]
	[DataRow(TimeSeriesStorageType.Int16, 1, 100000, short.MaxValue)]
	[DataRow(TimeSeriesStorageType.Int16, 1, -100000, short.MinValue)]
	public void WriteAndReadLimitedPrecision(
		TimeSeriesStorageType storageType,
		double storageFactor,
		double value,
		double expectedValue)
	{
		using var tempDir = new TempDirectory();
		var config = new TimeSeriesConfig()
		{
			StorageType = storageType,
			StorageFactor = storageFactor,
			Interval = Duration.Parse("PT5M"),
			Length = Duration.Parse("PT1H")
		};
		var time = new DateTime(2024, 1, 1, 6, 0, 0, DateTimeKind.Utc);

		using var series = new FileFixedTimeSeries(tempDir.FullName, "test", config);

		series.AddOrUpdate(new TimeValue(time, value));

		TestHelper.AssertRecord(new TimeValue(time, expectedValue), series.Get(time));
	}

	/// <summary>
	/// Checks that a record added in local, unspecified or UTC time is read back at the matching
	/// UTC time, on a grid in universal or local time depending on the interval.
	/// </summary>
	[TestMethod]
	// A grid in universal time, up to the daylight saving delta of 1 hour
	[DataRow("PT5M", "Europe/Berlin", "2024-01-10T07:00", DateTimeKind.Unspecified, "2024-01-10T06:00")]
	[DataRow("PT5M", "Europe/Berlin", "2024-01-10T07:00", DateTimeKind.Utc, "2024-01-10T07:00")]
	[DataRow("PT1H", "Europe/Berlin", "2024-07-10T07:00", DateTimeKind.Unspecified, "2024-07-10T05:00")]
	// A grid in local time
	[DataRow("PT3H", "Europe/Berlin", "2024-01-10T06:00", DateTimeKind.Unspecified, "2024-01-10T05:00")]
	[DataRow("PT3H", "Europe/Berlin", "2024-01-10T05:00", DateTimeKind.Utc, "2024-01-10T05:00")]
	[DataRow("P1D", "Europe/Berlin", "2024-01-10T00:00", DateTimeKind.Unspecified, "2024-01-09T23:00")]
	[DataRow("P1D", "Europe/Berlin", "2024-07-10T00:00", DateTimeKind.Unspecified, "2024-07-09T22:00")]
	[DataRow("P1D", "Europe/Berlin", "2024-01-09T23:00", DateTimeKind.Utc, "2024-01-09T23:00")]
	// A local time is read in the series' time zone, not the machine's
	[DataRow("P1D", "Europe/Berlin", "2024-01-10T00:00", DateTimeKind.Local, "2024-01-09T23:00")]
	// Without daylight saving time, always a grid in local time
	[DataRow("P1D", "Asia/Singapore", "2024-01-10T00:00", DateTimeKind.Unspecified, "2024-01-09T16:00")]
	[DataRow("P1D", "Etc/UTC", "2024-01-10T00:00", DateTimeKind.Unspecified, "2024-01-10T00:00")]
	public void WriteAndReadWithTimeZone(
		string interval,
		string timeZoneId,
		string time,
		DateTimeKind kind,
		string expectedUtc)
	{
		using var tempDir = new TempDirectory();
		var config = new TimeSeriesConfig()
		{
			StorageType = TimeSeriesStorageType.Float64,
			Interval = Duration.Parse(interval),
			Length = Duration.Parse("P10D"),
			TimeZone = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId)
		};
		var recordTime = DateTime.SpecifyKind(DateTime.Parse(time, CultureInfo.InvariantCulture), kind);
		using var series = new FileFixedTimeSeries(tempDir.FullName, "test", config);

		series.AddOrUpdate(new TimeValue(recordTime, 123.45));

		var readRecord = series.Get(recordTime);
		TestHelper.AssertRecord(new TimeValue(ParseUtc(expectedUtc), 123.45), readRecord);
		Assert.AreEqual(DateTimeKind.Utc, readRecord.Time.Kind);
	}

	/// <summary>
	/// Checks that daily records across a daylight saving change are stored at the local midnights,
	/// 23 or 25 hours apart in UTC.
	/// </summary>
	[TestMethod]
	// 23 hours from the spring change day to the next day
	[DataRow("2024-03-30", "2024-03-29T23:00", "2024-03-30T23:00", "2024-03-31T22:00")]
	// 25 hours from the autumn change day to the next day
	[DataRow("2024-10-26", "2024-10-25T22:00", "2024-10-26T22:00", "2024-10-27T23:00")]
	public void WriteAndReadDailyAcrossDaylightSavingChange(
		string firstDay,
		string expectedUtc1,
		string expectedUtc2,
		string expectedUtc3)
	{
		using var tempDir = new TempDirectory();
		var config = new TimeSeriesConfig()
		{
			Interval = Duration.Parse("P1D"),
			Length = Duration.Parse("P10D"),
			TimeZone = berlin
		};
		var day = DateTime.Parse(firstDay, CultureInfo.InvariantCulture);
		using var series = new FileFixedTimeSeries(tempDir.FullName, "test", config);

		series.AddOrUpdate(new TimeValue(day, 1));
		series.AddOrUpdate(new TimeValue(day.AddDays(1), 2));
		series.AddOrUpdate(new TimeValue(day.AddDays(2), 3));

		TestHelper.AssertRecords(
			[
				new TimeValue(ParseUtc(expectedUtc1), 1),
				new TimeValue(ParseUtc(expectedUtc2), 2),
				new TimeValue(ParseUtc(expectedUtc3), 3),
			],
			series.GetRange(DateTime.MinValue, DateTime.MaxValue).ToArray());
	}

	/// <summary>
	/// Checks that the daily record of a day whose midnight is skipped by a daylight saving change
	/// is stored at the first valid local time of that day.
	/// </summary>
	[TestMethod]
	public void WriteAndReadDailyAroundMissingMidnight()
	{
		using var tempDir = new TempDirectory();
		// Daylight saving time starts at midnight, so 2024-03-31 00:00 does not exist
		var config = new TimeSeriesConfig()
		{
			Interval = Duration.Parse("P1D"),
			Length = Duration.Parse("P10D"),
			TimeZone = TestTimeZones.MidnightDaylightSaving
		};
		using var series = new FileFixedTimeSeries(tempDir.FullName, "test", config);

		series.AddOrUpdate(new TimeValue(new DateTime(2024, 3, 30), 1));
		series.AddOrUpdate(new TimeValue(new DateTime(2024, 3, 31), 2));
		series.AddOrUpdate(new TimeValue(new DateTime(2024, 4, 1), 3));

		// The day of the change starts at the first valid time, 01:00 local
		TestHelper.AssertRecords(
			[
				new TimeValue(new DateTime(2024, 3, 30, 0, 0, 0, DateTimeKind.Utc), 1),
				new TimeValue(new DateTime(2024, 3, 31, 0, 0, 0, DateTimeKind.Utc), 2),
				new TimeValue(new DateTime(2024, 3, 31, 23, 0, 0, DateTimeKind.Utc), 3),
			],
			series.GetRange(DateTime.MinValue, DateTime.MaxValue).ToArray());
	}

	/// <summary>
	/// Checks that a daily record written in UTC at the moment of a skipped local midnight is read
	/// back at that time.
	/// </summary>
	[TestMethod]
	public void WriteDailyRecordAtMomentOfMissingMidnight()
	{
		using var tempDir = new TempDirectory();
		var config = new TimeSeriesConfig()
		{
			Interval = Duration.Parse("P1D"),
			Length = Duration.Parse("P10D"),
			TimeZone = TestTimeZones.MidnightDaylightSaving
		};
		var changeTime = new DateTime(2024, 3, 31, 0, 0, 0, DateTimeKind.Utc);
		using var series = new FileFixedTimeSeries(tempDir.FullName, "test", config);

		// In universal time, like an aggregator writes its interval start
		series.AddOrUpdate(new TimeValue(changeTime, 2));

		TestHelper.AssertRecord(new TimeValue(changeTime, 2), series.Get(changeTime));
	}

	/// <summary>
	/// Checks that a longer length is applied and keeps all records.
	/// </summary>
	[TestMethod]
	public void KeepRecordsWhenLengthGrows()
	{
		using var tempDir = new TempDirectory();
		var config = new TimeSeriesConfig()
		{
			StorageType = TimeSeriesStorageType.Int16,
			Interval = Duration.Parse("PT5M"),
			Length = Duration.Parse("PT1H")
		};
		TimeValue[] records = [
			new TimeValue(new DateTime(2024, 1, 1, 6, 0, 0, DateTimeKind.Utc), 11),
			new TimeValue(new DateTime(2024, 1, 1, 6, 5, 0, DateTimeKind.Utc), 22),
			new TimeValue(new DateTime(2024, 1, 1, 6, 10, 0, DateTimeKind.Utc), 33),
			new TimeValue(new DateTime(2024, 1, 1, 6, 15, 0, DateTimeKind.Utc), 44),
			new TimeValue(new DateTime(2024, 1, 1, 6, 30, 0, DateTimeKind.Utc), 55),
			new TimeValue(new DateTime(2024, 1, 1, 6, 40, 0, DateTimeKind.Utc), 66),
		];

		using var series = new FileFixedTimeSeries(tempDir.FullName, "test", config);

		foreach (var record in records)
		{
			series.AddOrUpdate(record);
		}

		series.ChangeLength(Duration.Parse("PT2H"));

		Assert.AreEqual(Duration.Parse("PT2H"), series.Config.Length);

		var readRecords = series.GetRange(DateTime.MinValue, DateTime.MaxValue).ToArray();
		Assert.HasCount(records.Length, readRecords);
		TestHelper.AssertRecords(records, readRecords);
	}

	/// <summary>
	/// Checks that ChangeLength replaces a temporary file left by an interrupted change and keeps
	/// the records.
	/// </summary>
	[TestMethod]
	public void IgnoreLeftoverTemporaryFileOnChangeLength()
	{
		using var tempDir = new TempDirectory();
		var config = new TimeSeriesConfig()
		{
			StorageType = TimeSeriesStorageType.Int16,
			Interval = Duration.Parse("PT5M"),
			Length = Duration.Parse("PT1H")
		};
		var newLength = Duration.Parse("PT2H");
		string fileNamePrefix = "test";
		// Left behind by an interrupted ChangeLength to the same length
		using (var leftover = new FileFixedTimeSeries(tempDir.FullName, "~tmp~" + fileNamePrefix, new(config) { Length = newLength }))
		{
			leftover.AddOrUpdate(new TimeValue(new DateTime(2024, 1, 1, 6, 20, 0, DateTimeKind.Utc), 99));
		}
		TimeValue[] records = [
			new TimeValue(new DateTime(2024, 1, 1, 6, 0, 0, DateTimeKind.Utc), 11),
			new TimeValue(new DateTime(2024, 1, 1, 6, 40, 0, DateTimeKind.Utc), 22),
		];
		using var series = new FileFixedTimeSeries(tempDir.FullName, fileNamePrefix, config);
		foreach (var record in records)
		{
			series.AddOrUpdate(record);
		}

		series.ChangeLength(newLength);

		var readRecords = series.GetRange(DateTime.MinValue, DateTime.MaxValue).ToArray();
		TestHelper.AssertRecords(records, readRecords);
	}

	/// <summary>
	/// Checks that reopening with a different length and allowRecreate copies the records into a
	/// file with the new length.
	/// </summary>
	[TestMethod]
	public void RecreateDifferentConfig()
	{
		using var tempDir = new TempDirectory();
		var config = new TimeSeriesConfig()
		{
			StorageType = TimeSeriesStorageType.Int16,
			Interval = Duration.Parse("PT5M"),
			Length = Duration.Parse("PT1H")
		};
		TimeValue[] records = [
			new TimeValue(new DateTime(2024, 1, 1, 6, 0, 0, DateTimeKind.Utc), 11),
			new TimeValue(new DateTime(2024, 1, 1, 6, 5, 0, DateTimeKind.Utc), 22),
			new TimeValue(new DateTime(2024, 1, 1, 6, 10, 0, DateTimeKind.Utc), 33),
			new TimeValue(new DateTime(2024, 1, 1, 6, 15, 0, DateTimeKind.Utc), 44),
			new TimeValue(new DateTime(2024, 1, 1, 6, 30, 0, DateTimeKind.Utc), 55),
			new TimeValue(new DateTime(2024, 1, 1, 6, 40, 0, DateTimeKind.Utc), 66),
		];

		using (var series = new FileFixedTimeSeries(tempDir.FullName, "test", config))
		{
			foreach (var record in records)
			{
				series.AddOrUpdate(record);
			}
		}

		config = new TimeSeriesConfig()
		{
			StorageType = TimeSeriesStorageType.Int16,
			Interval = Duration.Parse("PT5M"),
			Length = Duration.Parse("PT2H")
		};
		using (var series = new FileFixedTimeSeries(tempDir.FullName, "test", config, allowRecreate: true))
		{
			Assert.AreEqual(Duration.Parse("PT2H"), series.Config.Length);

			var readRecords = series.GetRange(DateTime.MinValue, DateTime.MaxValue).ToArray();
			Assert.HasCount(records.Length, readRecords);
			TestHelper.AssertRecords(records, readRecords);
		}
	}

	/// <summary>
	/// Checks that a reopened or recreated file takes the time zone from the given config.
	/// </summary>
	[TestMethod]
	[DataRow("PT1H")]   // Same length, file is opened
	[DataRow("PT2H")]   // Changed length, file is recreated
	public void KeepTimeZoneOfReopenedFile(string reopenLength)
	{
		using var tempDir = new TempDirectory();
		var timeZone = TimeZoneInfo.CreateCustomTimeZone("Test", TimeSpan.FromHours(5), "Test", "Test");
		var config = new TimeSeriesConfig()
		{
			StorageType = TimeSeriesStorageType.Int16,
			Interval = Duration.Parse("PT5M"),
			Length = Duration.Parse("PT1H"),
			TimeZone = timeZone
		};
		new FileFixedTimeSeries(tempDir.FullName, "test", config).Dispose();
		var reopenConfig = new TimeSeriesConfig(config) { Length = Duration.Parse(reopenLength) };

		using var series = new FileFixedTimeSeries(tempDir.FullName, "test", reopenConfig, allowRecreate: true);

		Assert.AreEqual(Duration.Parse(reopenLength), series.Config.Length);
		Assert.AreSame(timeZone, series.Config.TimeZone);
	}

	/// <summary>
	/// Checks that a file reopened with a different storage type keeps its own one, also with
	/// allowRecreate.
	/// </summary>
	[TestMethod]
	public void KeepStorageTypeOfReopenedFile()
	{
		using var tempDir = new TempDirectory();
		var config = new TimeSeriesConfig()
		{
			StorageType = TimeSeriesStorageType.Int16,
			Interval = Duration.Parse("PT5M"),
			Length = Duration.Parse("PT1H")
		};
		new FileFixedTimeSeries(tempDir.FullName, "test", config).Dispose();
		var reopenConfig = new TimeSeriesConfig(config) { StorageType = TimeSeriesStorageType.Float64 };

		using var series = new FileFixedTimeSeries(tempDir.FullName, "test", reopenConfig, allowRecreate: true);

		Assert.AreEqual(TimeSeriesStorageType.Int16, series.Config.StorageType);
	}

	/// <summary>
	/// Checks that a file with a truncated last record is read without that record and is cut back
	/// to its last complete record.
	/// </summary>
	[TestMethod]
	public void ReadIncompleteFile()
	{
		using var tempDir = new TempDirectory();
		var config = new TimeSeriesConfig()
		{
			StorageType = TimeSeriesStorageType.Int16,
			Interval = Duration.Parse("PT5M"),
			Length = Duration.Parse("PT1H")
		};
		TimeValue[] records = [
			new TimeValue(new DateTime(2024, 1, 1, 6, 0, 0, DateTimeKind.Utc), 11),
			new TimeValue(new DateTime(2024, 1, 1, 6, 5, 0, DateTimeKind.Utc), 22),
			new TimeValue(new DateTime(2024, 1, 1, 6, 10, 0, DateTimeKind.Utc), 33),
			new TimeValue(new DateTime(2024, 1, 1, 6, 15, 0, DateTimeKind.Utc), 44),
			new TimeValue(new DateTime(2024, 1, 1, 6, 30, 0, DateTimeKind.Utc), 55),
			new TimeValue(new DateTime(2024, 1, 1, 6, 40, 0, DateTimeKind.Utc), 66),
		];

		var series = new FileFixedTimeSeries(tempDir.FullName, "test", config);
		foreach (var record in records)
		{
			series.AddOrUpdate(record);
		}
		var readRecords = series.GetRange(DateTime.MinValue, DateTime.MaxValue).ToArray();
		Assert.HasCount(records.Length, readRecords);
		TestHelper.AssertRecords(records, readRecords);
		series.Dispose();
		Assert.AreEqual(81, new FileInfo(series.fileName).Length);

		var file = File.Open(series.fileName, FileMode.Open, FileAccess.ReadWrite);
		file.SetLength(file.Length - 1);
		file.Close();
		Assert.AreEqual(80, new FileInfo(series.fileName).Length);

		series = new FileFixedTimeSeries(tempDir.FullName, "test", config);
		readRecords = series.GetRange(DateTime.MinValue, DateTime.MaxValue).ToArray();
		Assert.HasCount(records.Length - 1, readRecords);
		TestHelper.AssertRecords(records[..^1], readRecords);
		series.Dispose();
		Assert.AreEqual(78, new FileInfo(series.fileName).Length);

		series = new FileFixedTimeSeries(tempDir.FullName, "test", config);
		readRecords = series.GetRange(DateTime.MinValue, DateTime.MaxValue).ToArray();
		Assert.HasCount(records.Length - 1, readRecords);
		TestHelper.AssertRecords(records[..^1], readRecords);
		series.Dispose();
	}

	/// <summary>
	/// Checks that Delete removes the file of a disposed series.
	/// </summary>
	[TestMethod]
	public void DeleteFile()
	{
		using var tempDir = new TempDirectory();
		var config = new TimeSeriesConfig()
		{
			Interval = Duration.Parse("PT5M"),
			Length = Duration.Parse("PT1H")
		};
		var series = new FileFixedTimeSeries(tempDir.FullName, "test", config);
		series.Dispose();

		Assert.IsTrue(File.Exists(series.fileName));

		series.Delete();

		Assert.IsFalse(File.Exists(series.fileName));
	}

	/// <summary>
	/// Checks that ReleaseUnusedCachePages keeps the pages used since the previous call, releases
	/// them on the next call, and does nothing after Dispose.
	/// </summary>
	[TestMethod]
	public void ReleaseUnusedCachePages()
	{
		using var tempDir = new TempDirectory();
		var config = new TimeSeriesConfig()
		{
			Interval = Duration.Parse("PT1M"),
			Length = Duration.Parse("P1D"),
			HasMinMaxValues = true
		};
		TimeValue[] records = [
			new TimeValue(new DateTime(2024, 1, 1, 1, 0, 0, DateTimeKind.Utc), 11),
			new TimeValue(new DateTime(2024, 1, 1, 3, 0, 0, DateTimeKind.Utc), 22),
			new TimeValue(new DateTime(2024, 1, 1, 5, 0, 0, DateTimeKind.Utc), 33),
			new TimeValue(new DateTime(2024, 1, 1, 7, 0, 0, DateTimeKind.Utc), 44),
			new TimeValue(new DateTime(2024, 1, 1, 9, 0, 0, DateTimeKind.Utc), 55),
			new TimeValue(new DateTime(2024, 1, 1, 11, 0, 0, DateTimeKind.Utc), 66),
			new TimeValue(new DateTime(2024, 1, 1, 13, 0, 0, DateTimeKind.Utc), 66),
			new TimeValue(new DateTime(2024, 1, 1, 15, 0, 0, DateTimeKind.Utc), 66),
			new TimeValue(new DateTime(2024, 1, 1, 17, 0, 0, DateTimeKind.Utc), 66),
			new TimeValue(new DateTime(2024, 1, 1, 19, 0, 0, DateTimeKind.Utc), 66),
			new TimeValue(new DateTime(2024, 1, 1, 21, 0, 0, DateTimeKind.Utc), 66),
			new TimeValue(new DateTime(2024, 1, 1, 23, 0, 0, DateTimeKind.Utc), 66),
		];

		var series = new FileFixedTimeSeries(tempDir.FullName, "test", config);
		foreach (var record in records)
		{
			series.AddOrUpdate(record);
		}

		Assert.AreEqual(9, series.UsedCachePages);

		series.ReleaseUnusedCachePages();

		Assert.AreEqual(9, series.UsedCachePages);

		series.ReleaseUnusedCachePages();

		Assert.AreEqual(0, series.UsedCachePages);

		series.Dispose();
		series.ReleaseUnusedCachePages();

		Assert.AreEqual(0, series.UsedCachePages);
	}

	/// <summary>
	/// Checks that a DoNotPersist record raises RecordAdded but is not stored and does not move the
	/// window.
	/// </summary>
	[TestMethod]
	public void EmitButNotStoreWithDoNotPersist()
	{
		using var tempDir = new TempDirectory();
		var config = new TimeSeriesConfig()
		{
			StorageType = TimeSeriesStorageType.Int16,
			Interval = Duration.Parse("PT15M"),
			Length = Duration.Parse("P1D")
		};
		using var series = new FileFixedTimeSeries(tempDir.FullName, "test", config);

		var captured = new List<TimeValue>();
		series.RecordAdded += (sender, record) => captured.Add(record);

		var time = new DateTime(2024, 1, 1, 6, 0, 0, DateTimeKind.Utc);
		series.AddOrUpdate(new TimeValue(time, 42), ProcessingFlags.DoNotPersist);

		// The event was raised
		Assert.HasCount(1, captured);
		TestHelper.AssertRecord(new TimeValue(time, 42), captured[0]);

		// But nothing was stored and the window did not advance
		Assert.IsTrue(series.Get(time).IsEmpty);
		Assert.AreEqual(DateTime.MinValue, series.EndTime);
	}

	/// <summary>
	/// Checks that a shorter length drops the oldest records outside the new window.
	/// </summary>
	[TestMethod]
	public void DropOldestRecordsWhenLengthShrinks()
	{
		using var tempDir = new TempDirectory();
		var config = new TimeSeriesConfig()
		{
			StorageType = TimeSeriesStorageType.Int16,
			Interval = Duration.Parse("PT5M"),
			Length = Duration.Parse("PT1H")
		};
		TimeValue[] records = [
			new TimeValue(new DateTime(2024, 1, 1, 6, 0, 0, DateTimeKind.Utc), 11),
			new TimeValue(new DateTime(2024, 1, 1, 6, 10, 0, DateTimeKind.Utc), 22),
			new TimeValue(new DateTime(2024, 1, 1, 6, 15, 0, DateTimeKind.Utc), 33),
			new TimeValue(new DateTime(2024, 1, 1, 6, 30, 0, DateTimeKind.Utc), 44),
			new TimeValue(new DateTime(2024, 1, 1, 6, 40, 0, DateTimeKind.Utc), 55),
		];
		using var series = new FileFixedTimeSeries(tempDir.FullName, "test", config);
		foreach (var record in records)
		{
			series.AddOrUpdate(record);
		}

		series.ChangeLength(Duration.Parse("PT30M"));

		// The window now ends at 6:40 and starts after 6:10
		Assert.AreEqual(Duration.Parse("PT30M"), series.Config.Length);
		TestHelper.AssertRecords(records[2..], series.GetRange(DateTime.MinValue, DateTime.MaxValue).ToArray());
	}

	/// <summary>
	/// Checks that a record before the window is neither stored nor raised.
	/// </summary>
	[TestMethod]
	public void IgnoreRecordOlderThanLength()
	{
		using var tempDir = new TempDirectory();
		var config = new TimeSeriesConfig()
		{
			StorageType = TimeSeriesStorageType.Int16,
			Interval = Duration.Parse("PT15M"),
			Length = Duration.Parse("PT1H")
		};
		using var series = new FileFixedTimeSeries(tempDir.FullName, "test", config);
		series.AddOrUpdate(new TimeValue(new DateTime(2024, 1, 1, 6, 0, 0, DateTimeKind.Utc), 11));
		series.AddOrUpdate(new TimeValue(new DateTime(2024, 1, 1, 8, 0, 0, DateTimeKind.Utc), 22));
		var captured = new List<TimeValue>();
		series.RecordAdded += (sender, record) => captured.Add(record);
		var oldTime = new DateTime(2024, 1, 1, 6, 30, 0, DateTimeKind.Utc);

		series.AddOrUpdate(new TimeValue(oldTime, 33));

		Assert.IsTrue(series.Get(oldTime).IsEmpty);
		Assert.IsEmpty(captured);
	}

	private static DateTime ParseUtc(string time) =>
		DateTime.SpecifyKind(DateTime.Parse(time, CultureInfo.InvariantCulture), DateTimeKind.Utc);
}
