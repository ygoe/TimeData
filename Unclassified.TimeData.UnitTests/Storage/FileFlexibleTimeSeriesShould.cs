using Unclassified.TimeData.Storage;

#pragma warning disable IDE0305 // Collection initialization can be simplified

namespace Unclassified.TimeData.UnitTests.Storage;

[TestClass]
public class FileFlexibleTimeSeriesShould : FlexibleTimeSeriesShould
{
	// The time of the clock that the PurgeFiles tests count the length back from
	private static readonly DateTime purgeTimeUtc = new(2024, 1, 31, 12, 0, 0, DateTimeKind.Utc);

	private TempDirectory? seriesDirectory;

	protected override FlexibleTimeSeries CreateSeries(string fileNamePrefix, TimeSeriesConfig config)
	{
		seriesDirectory ??= new TempDirectory();
		return new FileFlexibleTimeSeries(seriesDirectory.FullName, fileNamePrefix, config);
	}

	protected override void CloseFiles(FlexibleTimeSeries series) =>
		((FileFlexibleTimeSeries)series).CloseFiles();

	[TestCleanup]
	public void DeleteSeriesDirectory() => seriesDirectory?.Dispose();

	[TestMethod]
	public void WriteAndReadSimple()
	{
		using var tempDir = new TempDirectory();
		var config = new TimeSeriesConfig()
		{
			Interval = Duration.Parse("P1D"),
			Length = Duration.Parse("P31D")
		};
		TimeValue[] records = [
			new TimeValue(new DateTime(2024, 1, 1, 6, 0, 0, DateTimeKind.Utc), 12.3),
			new TimeValue(new DateTime(2024, 1, 1, 6, 15, 0, DateTimeKind.Utc), 3000),
			new TimeValue(new DateTime(2024, 1, 1, 20, 45, 0, DateTimeKind.Utc), 0.01),
		];

		using (var series = new FileFlexibleTimeSeries(tempDir.FullName, "", config))
		{
			foreach (var record in records)
			{
				series.AddOrUpdate(record);
			}
		}

		using (var series = new FileFlexibleTimeSeries(tempDir.FullName, "", config))
		{
			TestHelper.AssertRecord(records[0], series.Get(records[0].Time));
			TestHelper.AssertRecord(records[1], series.Get(records[1].Time));
			TestHelper.AssertRecord(records[2], series.Get(records[2].Time));

			// Try to read not-existent time in existing file
			TestHelper.AssertRecord(TimeValue.Empty, series.Get(new DateTime(2024, 1, 1, 20, 0, 0, DateTimeKind.Utc)));
			// Try to read time in non-existing file
			TestHelper.AssertRecord(TimeValue.Empty, series.Get(new DateTime(2025, 1, 1, 20, 0, 0, DateTimeKind.Utc)));
		}
	}

	[TestMethod]
	public void CombineStoredAndGivenConfigWithAutoConfig()
	{
		using var tempDir = new TempDirectory();
		var timeZone = TimeZoneInfo.CreateCustomTimeZone("Test", TimeSpan.FromHours(5), "Test", "Test");
		var storedConfig = new TimeSeriesConfig()
		{
			StorageType = TimeSeriesStorageType.Int16,
			StorageFactor = 0.1,
			HasMinMaxValues = true,
			Interval = Duration.Parse("P1D"),
			Length = Duration.Parse("P31D")
		};
		using (var series = new FileFlexibleTimeSeries(tempDir.FullName, "test", storedConfig))
		{
			series.AddOrUpdate(new TimeValue(new DateTime(2024, 1, 1, 6, 0, 0, DateTimeKind.Utc), 12.3));
		}
		var givenConfig = new TimeSeriesConfig()
		{
			Interval = Duration.Parse("P1D"),
			Length = Duration.Parse("P10D"),
			TimeZone = timeZone
		};

		using var reopened = new FileFlexibleTimeSeries(tempDir.FullName, "test", givenConfig, autoConfig: true);

		Assert.AreEqual(TimeSeriesStorageType.Int16, reopened.Config.StorageType);
		Assert.AreEqual(0.1, reopened.Config.StorageFactor);
		Assert.IsTrue(reopened.Config.HasMinMaxValues);
		Assert.AreEqual(Duration.Parse("P1D"), reopened.Config.Interval);
		Assert.AreEqual(Duration.Parse("P10D"), reopened.Config.Length);
		Assert.AreSame(timeZone, reopened.Config.TimeZone);
	}

	[TestMethod]
	[DataRow(false, true)]
	[DataRow(true, false)]
	public void KeepRecordLayoutOfExistingFile(bool storedHasMinMaxValues, bool givenHasMinMaxValues)
	{
		using var tempDir = new TempDirectory();
		var storedConfig = new TimeSeriesConfig()
		{
			StorageType = TimeSeriesStorageType.Int16,
			HasMinMaxValues = storedHasMinMaxValues,
			Interval = Duration.Parse("P1D"),
			Length = Duration.Parse("P31D")
		};
		var givenConfig = new TimeSeriesConfig()
		{
			StorageType = TimeSeriesStorageType.Float64,
			HasMinMaxValues = givenHasMinMaxValues,
			Interval = Duration.Parse("P1D"),
			Length = Duration.Parse("P31D")
		};
		var time1 = new DateTime(2024, 1, 1, 6, 0, 0, DateTimeKind.Utc);
		var time2 = new DateTime(2024, 1, 1, 6, 15, 0, DateTimeKind.Utc);
		var time3 = new DateTime(2024, 1, 1, 6, 30, 0, DateTimeKind.Utc);
		using (var series = new FileFlexibleTimeSeries(tempDir.FullName, "", storedConfig))
		{
			series.AddOrUpdate(new TimeValue(time1, 12, 10, 14));
			series.AddOrUpdate(new TimeValue(time2, 30, 20, 40));
		}
		using var reopened = new FileFlexibleTimeSeries(tempDir.FullName, "", givenConfig);

		reopened.AddOrUpdate(new TimeValue(time3, 50, 45, 55));

		// Min/max values are kept only where both the file and the series have them
		TimeValue[] expected = [
			new TimeValue(time1, 12, 0, 0),
			new TimeValue(time2, 30, 0, 0),
			new TimeValue(time3, 50, 0, 0),
		];
		TestHelper.AssertRecordsWithMinMax(expected, reopened.GetRange(time1, time3.AddMinutes(1)));
		reopened.CloseFiles();
		TestHelper.AssertRecordsWithMinMax(expected, reopened.GetRange(time1, time3.AddMinutes(1)));
	}

	[TestMethod]
	public void DeleteRecord()
	{
		using var tempDir = new TempDirectory();
		var config = new TimeSeriesConfig()
		{
			Interval = Duration.Parse("P1D"),
			Length = Duration.Parse("P31D")
		};
		TimeValue[] records = [
			new TimeValue(new DateTime(2024, 1, 1, 6, 0, 0, DateTimeKind.Utc), 12.3),
			new TimeValue(new DateTime(2024, 1, 1, 6, 15, 0, DateTimeKind.Utc), 3000),
			TimeValue.EmptyFor(new DateTime(2024, 1, 1, 6, 15, 0, DateTimeKind.Utc)),
			new TimeValue(new DateTime(2024, 1, 1, 20, 45, 0, DateTimeKind.Utc), 0.01),
		];

		using (var series = new FileFlexibleTimeSeries(tempDir.FullName, "", config))
		{
			foreach (var record in records)
			{
				series.AddOrUpdate(record);
			}
		}

		using (var series = new FileFlexibleTimeSeries(tempDir.FullName, "", config))
		{
			TestHelper.AssertRecord(records[0], series.Get(records[0].Time));
			TestHelper.AssertRecord(TimeValue.Empty, series.Get(records[1].Time));
			TestHelper.AssertRecord(records[3], series.Get(records[3].Time));

			TestHelper.AssertRecord(TimeValue.Empty, series.Get(new DateTime(2024, 1, 1, 20, 0, 0, DateTimeKind.Utc)));
		}
	}

	[TestMethod]
	public void WriteAndReadUnsorted()
	{
		using var tempDir = new TempDirectory();
		var config = new TimeSeriesConfig()
		{
			StorageType = TimeSeriesStorageType.Int16,
			Interval = Duration.Parse("P1D"),
			Length = Duration.Parse("P31D"),
		};
		TimeValue[] records = [
			new TimeValue(new DateTime(2024, 1, 1, 6, 0, 0, DateTimeKind.Utc), 10),
			new TimeValue(new DateTime(2024, 1, 1, 6, 45, 0, DateTimeKind.Utc), 20),
			new TimeValue(new DateTime(2024, 1, 1, 6, 20, 0, DateTimeKind.Utc), 30),
			new TimeValue(new DateTime(2024, 1, 1, 6, 15, 0, DateTimeKind.Utc), 40),
			new TimeValue(new DateTime(2024, 1, 1, 6, 30, 0, DateTimeKind.Utc), 50),
			new TimeValue(new DateTime(2024, 1, 1, 6, 5, 0, DateTimeKind.Utc), 60),
		];

		using var series = new FileFlexibleTimeSeries(tempDir.FullName, "", config);

		foreach (var record in records)
		{
			series.AddOrUpdate(record);
		}

		for (int i = 0; i < records.Length; i++)
		{
			TestHelper.AssertRecord(records[i], series.Get(records[i].Time));
		}

		var readRecords = series.GetRange(
			new DateTime(2024, 1, 1, 5, 0, 0, DateTimeKind.Utc),
			new DateTime(2024, 1, 1, 7, 0, 0, DateTimeKind.Utc)).ToArray();

		Assert.AreEqual(records.Length, readRecords.Length);
		TestHelper.AssertRecords([.. records.OrderBy(r => r.Time)], readRecords);
	}

	[TestMethod]
	public void WriteAndReadMultiFile()
	{
		using var tempDir = new TempDirectory();
		var config = new TimeSeriesConfig()
		{
			StorageType = TimeSeriesStorageType.Int8,
			Interval = Duration.Parse("P1D"),
			Length = Duration.Parse("P31D"),
		};
		TimeValue[] records = [
			new TimeValue(new DateTime(2024, 1, 1, 6, 0, 0, DateTimeKind.Utc), 12),
			new TimeValue(new DateTime(2024, 1, 1, 6, 55, 0, DateTimeKind.Utc), 34),
			new TimeValue(new DateTime(2024, 1, 2, 7, 0, 0, DateTimeKind.Utc), 56),
			new TimeValue(new DateTime(2024, 1, 5, 6, 45, 0, DateTimeKind.Utc), 40),
			new TimeValue(new DateTime(2024, 1, 5, 9, 30, 0, DateTimeKind.Utc), 78),
		];

		using var series = new FileFlexibleTimeSeries(tempDir.FullName, "", config);

		Assert.IsFalse(File.Exists(Path.Combine(tempDir.FullName, "2024-01-01.db")));

		series.AddOrUpdate(records[0]);
		series.Flush();

		TestHelper.AssertRecord(records[0], series.Get(records[0].Time));
		Assert.IsTrue(File.Exists(Path.Combine(tempDir.FullName, "2024-01-01.db")));
		Assert.IsFalse(File.Exists(Path.Combine(tempDir.FullName, "2024-01-02.db")));

		long fileSizeBeforeWrite = new FileInfo(Path.Combine(tempDir.FullName, "2024-01-01.db")).Length;
		series.AddOrUpdate(records[1]);
		series.Flush();
		long fileSizeAfterWrite = new FileInfo(Path.Combine(tempDir.FullName, "2024-01-01.db")).Length;

		Assert.IsTrue(fileSizeAfterWrite > fileSizeBeforeWrite);
		TestHelper.AssertRecord(records[0], series.Get(records[0].Time));
		TestHelper.AssertRecord(records[1], series.Get(records[1].Time));
		Assert.IsTrue(File.Exists(Path.Combine(tempDir.FullName, "2024-01-01.db")));
		Assert.IsFalse(File.Exists(Path.Combine(tempDir.FullName, "2024-01-02.db")));

		series.AddOrUpdate(records[2]);
		series.Flush();

		TestHelper.AssertRecord(records[0], series.Get(records[0].Time));
		TestHelper.AssertRecord(records[1], series.Get(records[1].Time));
		TestHelper.AssertRecord(records[2], series.Get(records[2].Time));
		Assert.IsTrue(File.Exists(Path.Combine(tempDir.FullName, "2024-01-01.db")));
		Assert.IsTrue(File.Exists(Path.Combine(tempDir.FullName, "2024-01-02.db")));

		series.AddOrUpdate(records[3]);
		series.Flush();

		TestHelper.AssertRecord(records[0], series.Get(records[0].Time));
		TestHelper.AssertRecord(records[1], series.Get(records[1].Time));
		TestHelper.AssertRecord(records[2], series.Get(records[2].Time));
		TestHelper.AssertRecord(records[3], series.Get(records[3].Time));
		Assert.IsTrue(File.Exists(Path.Combine(tempDir.FullName, "2024-01-01.db")));
		Assert.IsTrue(File.Exists(Path.Combine(tempDir.FullName, "2024-01-02.db")));
		Assert.IsTrue(File.Exists(Path.Combine(tempDir.FullName, "2024-01-05.db")));

		series.CloseFiles();

		series.AddOrUpdate(records[4]);
		series.Flush();

		TestHelper.AssertRecord(records[0], series.Get(records[0].Time));
		TestHelper.AssertRecord(records[1], series.Get(records[1].Time));
		TestHelper.AssertRecord(records[2], series.Get(records[2].Time));
		TestHelper.AssertRecord(records[3], series.Get(records[3].Time));
		TestHelper.AssertRecord(records[4], series.Get(records[4].Time));
		Assert.IsTrue(File.Exists(Path.Combine(tempDir.FullName, "2024-01-01.db")));
		Assert.IsTrue(File.Exists(Path.Combine(tempDir.FullName, "2024-01-02.db")));
		Assert.IsTrue(File.Exists(Path.Combine(tempDir.FullName, "2024-01-05.db")));

		series.Dispose();
		series.Delete();

		Assert.IsFalse(File.Exists(Path.Combine(tempDir.FullName, "2024-01-01.db")));
		Assert.IsFalse(File.Exists(Path.Combine(tempDir.FullName, "2024-01-02.db")));
		Assert.IsFalse(File.Exists(Path.Combine(tempDir.FullName, "2024-01-05.db")));
	}

	[TestMethod]
	public void WriteAndReadRangeMultiFile()
	{
		using var tempDir = new TempDirectory();
		var config = new TimeSeriesConfig()
		{
			StorageType = TimeSeriesStorageType.Int16,
			Interval = Duration.Parse("P1D"),
			Length = Duration.Parse("P31D"),
		};
		TimeValue[] records = [
			new TimeValue(new DateTime(2024, 1, 1, 6, 0, 0, DateTimeKind.Utc), 11),
			new TimeValue(new DateTime(2024, 1, 1, 6, 5, 0, DateTimeKind.Utc), 22),
			new TimeValue(new DateTime(2024, 1, 2, 6, 10, 0, DateTimeKind.Utc), 33),
			new TimeValue(new DateTime(2024, 1, 2, 6, 15, 0, DateTimeKind.Utc), 44),
			new TimeValue(new DateTime(2024, 1, 3, 6, 30, 0, DateTimeKind.Utc), 55),
			new TimeValue(new DateTime(2024, 1, 7, 6, 40, 0, DateTimeKind.Utc), 66),
		];

		using var series = new FileFlexibleTimeSeries(tempDir.FullName, "", config);

		foreach (var record in records)
		{
			series.AddOrUpdate(record);
		}

		// Read full range
		var readRecords = series.GetRange(
			new DateTime(2024, 1, 1, 5, 0, 0, DateTimeKind.Utc),
			new DateTime(2024, 1, 8, 7, 0, 0, DateTimeKind.Utc)).ToArray();

		Assert.AreEqual(records.Length, readRecords.Length);
		TestHelper.AssertRecords(records, readRecords);

		// Read start
		readRecords = series.GetRange(
			new DateTime(2024, 1, 1, 5, 0, 0, DateTimeKind.Utc),
			new DateTime(2024, 1, 2, 6, 15, 0, DateTimeKind.Utc)).ToArray();

		Assert.AreEqual(4, readRecords.Length);
		TestHelper.AssertRecords(records[..4], readRecords);

		// Read end
		readRecords = series.GetRange(
			new DateTime(2024, 1, 3, 6, 30, 0, DateTimeKind.Utc),
			new DateTime(2024, 1, 8, 7, 0, 0, DateTimeKind.Utc)).ToArray();

		Assert.AreEqual(2, readRecords.Length);
		TestHelper.AssertRecords(records[4..], readRecords);

		// Also require to reopen existing files
		series.CloseFiles();

		// Read middle
		readRecords = series.GetRange(
			new DateTime(2024, 1, 2, 6, 0, 0, DateTimeKind.Utc),
			new DateTime(2024, 1, 3, 7, 0, 0, DateTimeKind.Utc)).ToArray();

		Assert.AreEqual(3, readRecords.Length);
		TestHelper.AssertRecords(records[2..5], readRecords);
	}

	[TestMethod]
	[DataRow("PT0.0000001S", "2024-01-02T03-04-05-0060000")]
	[DataRow("PT0.000001S", "2024-01-02T03-04-05-006000")]
	[DataRow("PT0.001S", "2024-01-02T03-04-05-006")]
	[DataRow("PT1S", "2024-01-02T03-04-05")]
	[DataRow("PT1M", "2024-01-02T03-04")]
	[DataRow("PT2M", "2024-01-02T03-04")]
	[DataRow("PT1H", "2024-01-02T03")]
	[DataRow("P1D", "2024-01-02")]
	[DataRow("P49D", "2023-12-18")]   // longest allowed interval in days
	[DataRow("P1M", "2024-01")]
	public void CreateFilesWithCorrectTimePattern(string intervalStr, string expectedFileName)
	{
		using var tempDir = new TempDirectory();
		var config = new TimeSeriesConfig()
		{
			StorageType = TimeSeriesStorageType.Int8,
			Interval = Duration.Parse(intervalStr),
			Length = Duration.Parse(intervalStr) * 2,
		};
		using var series = new FileFlexibleTimeSeries(tempDir.FullName, "", config);
		var record = new TimeValue(new DateTime(2024, 1, 2, 3, 4, 5, 6, DateTimeKind.Utc), 1);

		series.AddOrUpdate(record);
		series.Flush();

		CollectionAssert.AreEqual(
			new[] { expectedFileName + ".db" },
			Directory.GetFiles(tempDir.FullName).Select(f => Path.GetFileName(f)).ToArray());
	}

	[TestMethod]
	public void GetFirstFromEmptyFile()
	{
		using var tempDir = new TempDirectory();
		var config = new TimeSeriesConfig()
		{
			Interval = Duration.Parse("PT5M"),
			Length = Duration.Parse("P1D")
		};
		TimeValue[] records = [
			new TimeValue(new DateTime(2024, 1, 1, 6, 0, 0, DateTimeKind.Utc), 11),
			TimeValue.EmptyFor(new DateTime(2024, 1, 1, 6, 0, 0, DateTimeKind.Utc)),
		];
		using var series = new FileFlexibleTimeSeries(tempDir.FullName, "", config);
		foreach (var record in records)
		{
			series.AddOrUpdate(record);
		}
		// Optimise the file to make it empty. Normally, files are only created when a record is added.
		series.Optimize();

		var readRecords = series.GetFirst(DateTime.MinValue, 1).ToArray();

		Assert.AreEqual(0, readRecords.Length);

		readRecords = series.GetFirst(DateTime.MaxValue, 1).ToArray();

		Assert.AreEqual(0, readRecords.Length);
	}

	[TestMethod]
	public void PurgeFiles()
	{
		using var tempDir = new TempDirectory();
		var config = new TimeSeriesConfig()
		{
			StorageType = TimeSeriesStorageType.Int16,
			Interval = Duration.Parse("P1D"),
			Length = Duration.Parse("P5D"),
		};
		TimeValue[] records = [
			new TimeValue(new DateTime(2024, 1, 24, 5, 0, 0, DateTimeKind.Utc), 11),
			new TimeValue(new DateTime(2024, 1, 25, 7, 0, 0, DateTimeKind.Utc), 22),
			new TimeValue(new DateTime(2024, 1, 26, 5, 0, 0, DateTimeKind.Utc), 33),
			new TimeValue(new DateTime(2024, 1, 27, 5, 0, 0, DateTimeKind.Utc), 44),
			new TimeValue(new DateTime(2024, 1, 28, 5, 0, 0, DateTimeKind.Utc), 55),
			new TimeValue(new DateTime(2024, 1, 29, 5, 0, 0, DateTimeKind.Utc), 66),
		];
		using var series = CreateSeriesAt(tempDir, config, purgeTimeUtc);
		foreach (var record in records)
		{
			series.AddOrUpdate(record);
		}

		series.PurgeFiles();

		// The length counts back to 2024-01-26 12:00, whose file is kept
		CollectionAssert.AreEqual(
			new[] { "2024-01-26.db", "2024-01-27.db", "2024-01-28.db", "2024-01-29.db" },
			GetFileNames(tempDir));
		TestHelper.AssertRecords(
			records[2..],
			series.GetRange(DateTime.MinValue, DateTime.MaxValue).ToArray());
	}

	[TestMethod]
	public void PurgeFilesKeepsFileWithLatestRecord()
	{
		using var tempDir = new TempDirectory();
		var config = new TimeSeriesConfig()
		{
			StorageType = TimeSeriesStorageType.Int16,
			Interval = Duration.Parse("P1D"),
			Length = Duration.Parse("P5D"),
		};
		// All records are older than the length, so nothing would remain without keeping the latest
		TimeValue[] records = [
			new TimeValue(new DateTime(2024, 1, 11, 5, 0, 0, DateTimeKind.Utc), 11),
			new TimeValue(new DateTime(2024, 1, 21, 7, 0, 0, DateTimeKind.Utc), 22),
		];
		using var series = CreateSeriesAt(tempDir, config, purgeTimeUtc);
		foreach (var record in records)
		{
			series.AddOrUpdate(record);
		}

		series.PurgeFiles();

		CollectionAssert.AreEqual(new[] { "2024-01-21.db" }, GetFileNames(tempDir));
		TestHelper.AssertRecords(records[1..], series.GetLatest(DateTime.MaxValue, 1).ToArray());
	}

	[TestMethod]
	public void PurgeFilesDeletesFileWithOnlyDeletedRecords()
	{
		using var tempDir = new TempDirectory();
		var config = new TimeSeriesConfig()
		{
			StorageType = TimeSeriesStorageType.Int16,
			Interval = Duration.Parse("P1D"),
			Length = Duration.Parse("P5D"),
		};
		var latestTime = new DateTime(2024, 1, 21, 7, 0, 0, DateTimeKind.Utc);
		TimeValue[] records = [
			new TimeValue(new DateTime(2024, 1, 11, 5, 0, 0, DateTimeKind.Utc), 11),
			new TimeValue(latestTime, 22),
		];
		using var series = CreateSeriesAt(tempDir, config, purgeTimeUtc);
		foreach (var record in records)
		{
			series.AddOrUpdate(record);
		}
		// The newest file now only contains a tombstone, so the older file holds the latest record
		series.AddOrUpdate(TimeValue.EmptyFor(latestTime));

		series.PurgeFiles();

		CollectionAssert.AreEqual(new[] { "2024-01-11.db" }, GetFileNames(tempDir));
		TestHelper.AssertRecords(records[..1], series.GetLatest(DateTime.MaxValue, 1).ToArray());
	}

	[TestMethod]
	public void PurgeFilesKeepsFilesWithinLengthOfTimeProvider()
	{
		using var tempDir = new TempDirectory();
		var config = new TimeSeriesConfig()
		{
			StorageType = TimeSeriesStorageType.Int16,
			Interval = Duration.Parse("P1D"),
			Length = Duration.Parse("P5D"),
		};
		using var series = CreateSeriesAt(tempDir, config, purgeTimeUtc);
		series.AddOrUpdate(new TimeValue(purgeTimeUtc.AddDays(-10), 11));
		series.AddOrUpdate(new TimeValue(purgeTimeUtc.AddDays(-3), 22));
		series.AddOrUpdate(new TimeValue(purgeTimeUtc.AddDays(-1), 33));

		series.PurgeFiles();

		// The system clock would count back from today and keep only the file of the latest record
		CollectionAssert.AreEqual(new[] { "2024-01-28.db", "2024-01-30.db" }, GetFileNames(tempDir));
	}

	[TestMethod]
	public void CountStartTimeBackFromTimeProvider()
	{
		using var tempDir = new TempDirectory();
		var config = new TimeSeriesConfig()
		{
			StorageType = TimeSeriesStorageType.Int16,
			Interval = Duration.Parse("P1D"),
			Length = Duration.Parse("P5D"),
		};
		var nowUtc = DateTime.UtcNow.Date.AddDays(-30).AddHours(12);

		using var series = new FileFlexibleTimeSeries(
			tempDir.FullName,
			"",
			config,
			timeProvider: new FixedTimeProvider(nowUtc));

		Assert.AreEqual(nowUtc.AddDays(-5), series.StartTime);
	}

	[TestMethod]
	public void PurgeFilesRemovesCachedFileNames()
	{
		using var tempDir = new TempDirectory();
		var config = new TimeSeriesConfig()
		{
			StorageType = TimeSeriesStorageType.Int16,
			Interval = Duration.Parse("P1D"),
			Length = Duration.Parse("P5D"),
		};
		TimeValue[] records = [
			new TimeValue(new DateTime(2024, 1, 24, 5, 0, 0, DateTimeKind.Utc), 11),
			new TimeValue(new DateTime(2024, 1, 25, 7, 0, 0, DateTimeKind.Utc), 22),
			new TimeValue(new DateTime(2024, 1, 26, 5, 0, 0, DateTimeKind.Utc), 33),
		];
		using var series = CreateSeriesAt(tempDir, config, purgeTimeUtc);
		foreach (var record in records)
		{
			series.AddOrUpdate(record);
		}
		// Read beyond the oldest file so that the missing file fills the file name cache
		_ = series.GetRange(purgeTimeUtc.AddDays(-9), DateTime.MaxValue).ToArray();
		CollectionAssert.AreEqual(
			new[] { "2024-01-24.db", "2024-01-25.db", "2024-01-26.db" },
			series.cachedFileNames?.ToArray());

		series.PurgeFiles();

		CollectionAssert.AreEqual(new[] { "2024-01-26.db" }, series.cachedFileNames?.ToArray());
	}

	[TestMethod]
	public void FindFileCreatedAfterCachingFileNames()
	{
		using var tempDir = new TempDirectory();
		var config = new TimeSeriesConfig()
		{
			StorageType = TimeSeriesStorageType.Int16,
			Interval = Duration.Parse("PT1H"),
			Length = Duration.Parse("P1D"),
		};
		var record = new TimeValue(new DateTime(2024, 1, 1, 8, 30, 0, DateTimeKind.Utc), 42);
		var startTime = new DateTime(2024, 1, 1, 6, 0, 0, DateTimeKind.Utc);
		var endTime = new DateTime(2024, 1, 1, 12, 0, 0, DateTimeKind.Utc);

		using var series = new FileFlexibleTimeSeries(tempDir.FullName, "", config);

		// Read from the still empty series to fill the file name cache
		Assert.AreEqual(0, series.GetRange(startTime, endTime).Count());
		Assert.AreEqual(0, series.cachedFileNames?.Count);

		series.AddOrUpdate(record);

		// Both read paths must see the new file, not the state at the time of caching
		var readRecords = series.GetRange(startTime, endTime).ToArray();

		Assert.AreEqual(1, readRecords.Length);
		TestHelper.AssertRecords([record], readRecords);

		readRecords = series.GetLatest(endTime, 1).ToArray();

		Assert.AreEqual(1, readRecords.Length);
		TestHelper.AssertRecords([record], readRecords);
	}

	[TestMethod]
	public void KeepSortedFileWithoutEmptyRecordsOnOptimize()
	{
		using var tempDir = new TempDirectory();
		var config = new TimeSeriesConfig()
		{
			StorageType = TimeSeriesStorageType.Int16,
			Interval = Duration.Parse("P1D"),
			Length = Duration.Parse("P31D"),
		};
		List<TimeValue> records = [
			new TimeValue(new DateTime(2024, 1, 1, 6, 0, 0, DateTimeKind.Utc), 10),
			new TimeValue(new DateTime(2024, 1, 1, 6, 5, 0, DateTimeKind.Utc), 20),
			new TimeValue(new DateTime(2024, 1, 1, 6, 15, 0, DateTimeKind.Utc), 30),
			new TimeValue(new DateTime(2024, 1, 1, 6, 20, 0, DateTimeKind.Utc), 40),
			new TimeValue(new DateTime(2024, 1, 1, 6, 30, 0, DateTimeKind.Utc), 50),
			new TimeValue(new DateTime(2024, 1, 1, 6, 30, 0, DateTimeKind.Utc), 51),
			new TimeValue(new DateTime(2024, 1, 1, 6, 45, 0, DateTimeKind.Utc), 60),
		];

		using var series = new FileFlexibleTimeSeries(tempDir.FullName, "test.", config);

		foreach (var record in records)
		{
			series.AddOrUpdate(record);
		}
		series.Flush();

		long fileSizeBeforeOptimize = new FileInfo(Path.Combine(tempDir.FullName, "test.2024-01-01.db")).Length;
		series.CloseFiles();
		series.Optimize();
		long fileSizeAfterOptimize = new FileInfo(Path.Combine(tempDir.FullName, "test.2024-01-01.db")).Length;

		Assert.AreEqual(fileSizeBeforeOptimize, fileSizeAfterOptimize);

		var readRecords = series.GetRange(
			new DateTime(2024, 1, 1, 5, 0, 0, DateTimeKind.Utc),
			new DateTime(2024, 1, 1, 7, 0, 0, DateTimeKind.Utc)).ToArray();

		// Adjust input data for expected result
		records.RemoveAt(4);

		Assert.AreEqual(records.Count, readRecords.Length);
		TestHelper.AssertRecords(records, readRecords);
	}

	[TestMethod]
	public void OptimizeUnsorted()
	{
		using var tempDir = new TempDirectory();
		var config = new TimeSeriesConfig()
		{
			StorageType = TimeSeriesStorageType.Int16,
			Interval = Duration.Parse("P1D"),
			Length = Duration.Parse("P31D"),
		};
		List<TimeValue> records = [
			new TimeValue(new DateTime(2024, 1, 1, 6, 0, 0, DateTimeKind.Utc), 10),
			new TimeValue(new DateTime(2024, 1, 1, 6, 45, 0, DateTimeKind.Utc), 20),
			new TimeValue(new DateTime(2024, 1, 1, 6, 20, 0, DateTimeKind.Utc), 30),
			new TimeValue(new DateTime(2024, 1, 1, 6, 15, 0, DateTimeKind.Utc), 40),
			new TimeValue(new DateTime(2024, 1, 1, 6, 30, 0, DateTimeKind.Utc), 50),
			new TimeValue(new DateTime(2024, 1, 1, 6, 5, 0, DateTimeKind.Utc), 60),
			new TimeValue(new DateTime(2024, 1, 1, 6, 30, 0, DateTimeKind.Utc), 70),
		];

		using var series = new FileFlexibleTimeSeries(tempDir.FullName, "test.", config);

		foreach (var record in records)
		{
			series.AddOrUpdate(record);
		}
		series.Flush();

		long fileSizeBeforeOptimize = new FileInfo(Path.Combine(tempDir.FullName, "test.2024-01-01.db")).Length;
		series.Optimize();
		long fileSizeAfterOptimize = new FileInfo(Path.Combine(tempDir.FullName, "test.2024-01-01.db")).Length;

		Assert.IsTrue(fileSizeAfterOptimize < fileSizeBeforeOptimize);

		var readRecords = series.GetRange(
			new DateTime(2024, 1, 1, 5, 0, 0, DateTimeKind.Utc),
			new DateTime(2024, 1, 1, 7, 0, 0, DateTimeKind.Utc)).ToArray();

		// Adjust input data for expected result
		records.RemoveAt(4);

		Assert.AreEqual(records.Count, readRecords.Length);
		TestHelper.AssertRecords([.. records.OrderBy(r => r.Time)], readRecords);
	}

	[TestMethod]
	public void OptimizeEmptyRecords()
	{
		using var tempDir = new TempDirectory();
		var config = new TimeSeriesConfig()
		{
			StorageType = TimeSeriesStorageType.Int16,
			Interval = Duration.Parse("P1D"),
			Length = Duration.Parse("P31D"),
		};
		List<TimeValue> records = [
			new TimeValue(new DateTime(2024, 1, 1, 6, 0, 0, DateTimeKind.Utc), 10),
			new TimeValue(new DateTime(2024, 1, 1, 6, 5, 0, DateTimeKind.Utc), 20),
			new TimeValue(new DateTime(2024, 1, 1, 6, 15, 0, DateTimeKind.Utc), 30),
			new TimeValue(new DateTime(2024, 1, 1, 6, 20, 0, DateTimeKind.Utc), 40),
			new TimeValue(new DateTime(2024, 1, 1, 6, 30, 0, DateTimeKind.Utc), 50),
			new TimeValue(new DateTime(2024, 1, 1, 6, 35, 0, DateTimeKind.Utc), 0, TimeValueFlags.EmptyRecord),
			new TimeValue(new DateTime(2024, 1, 1, 6, 45, 0, DateTimeKind.Utc), 60),
		];

		using var series = new FileFlexibleTimeSeries(tempDir.FullName, "test.", config);

		foreach (var record in records)
		{
			series.AddOrUpdate(record);
		}
		series.Flush();

		long fileSizeBeforeOptimize = new FileInfo(Path.Combine(tempDir.FullName, "test.2024-01-01.db")).Length;
		series.CloseFiles();
		series.Optimize();
		long fileSizeAfterOptimize = new FileInfo(Path.Combine(tempDir.FullName, "test.2024-01-01.db")).Length;

		Assert.IsTrue(fileSizeAfterOptimize < fileSizeBeforeOptimize);

		var readRecords = series.GetRange(
			new DateTime(2024, 1, 1, 5, 0, 0, DateTimeKind.Utc),
			new DateTime(2024, 1, 1, 7, 0, 0, DateTimeKind.Utc)).ToArray();

		// Adjust input data for expected result
		records.RemoveAt(5);

		Assert.AreEqual(records.Count, readRecords.Length);
		TestHelper.AssertRecords(records, readRecords);
	}

	[TestMethod]
	public void ReadIncompleteFile()
	{
		using var tempDir = new TempDirectory();
		var config = new TimeSeriesConfig()
		{
			StorageType = TimeSeriesStorageType.Int16,
			Interval = Duration.Parse("PT1H"),
			Length = Duration.Parse("P1D")
		};
		TimeValue[] records = [
			new TimeValue(new DateTime(2024, 1, 1, 6, 0, 0, DateTimeKind.Utc), 11),
			new TimeValue(new DateTime(2024, 1, 1, 6, 5, 0, DateTimeKind.Utc), 22),
			new TimeValue(new DateTime(2024, 1, 1, 6, 10, 0, DateTimeKind.Utc), 33),
			new TimeValue(new DateTime(2024, 1, 1, 6, 15, 0, DateTimeKind.Utc), 44),
			new TimeValue(new DateTime(2024, 1, 1, 6, 30, 0, DateTimeKind.Utc), 55),
			new TimeValue(new DateTime(2024, 1, 1, 6, 40, 0, DateTimeKind.Utc), 66),
		];

		var series = new FileFlexibleTimeSeries(tempDir.FullName, "", config);
		foreach (var record in records)
		{
			series.AddOrUpdate(record);
		}
		var readRecords = series.GetRange(DateTime.MinValue, DateTime.MaxValue).ToArray();
		Assert.AreEqual(records.Length, readRecords.Length);
		TestHelper.AssertRecords(records, readRecords);
		series.Dispose();
		string fileName = Path.Combine(tempDir.FullName, "2024-01-01T06.db");
		Assert.AreEqual(69, new FileInfo(fileName).Length);

		var file = File.Open(fileName, FileMode.Open, FileAccess.ReadWrite);
		file.SetLength(file.Length - 1);
		file.Close();
		Assert.AreEqual(68, new FileInfo(fileName).Length);

		series = new FileFlexibleTimeSeries(tempDir.FullName, "", config);
		readRecords = series.GetRange(DateTime.MinValue, DateTime.MaxValue).ToArray();
		Assert.AreEqual(records.Length - 1, readRecords.Length);
		TestHelper.AssertRecords(records[..^1], readRecords);
		series.Dispose();
		Assert.AreEqual(62, new FileInfo(fileName).Length);

		series = new FileFlexibleTimeSeries(tempDir.FullName, "", config);
		readRecords = series.GetRange(DateTime.MinValue, DateTime.MaxValue).ToArray();
		Assert.AreEqual(records.Length - 1, readRecords.Length);
		TestHelper.AssertRecords(records[..^1], readRecords);
		series.Dispose();
	}

	[TestMethod]
	public void CloseUnusedFiles()
	{
		using var tempDir = new TempDirectory();
		var config = new TimeSeriesConfig()
		{
			Interval = Duration.Parse("PT1H"),
			Length = Duration.Parse("P1D")
		};
		TimeValue[] records = [
			new TimeValue(new DateTime(2024, 1, 1, 6, 0, 0, DateTimeKind.Utc), 11),
			new TimeValue(new DateTime(2024, 1, 1, 6, 5, 0, DateTimeKind.Utc), 22),
			new TimeValue(new DateTime(2024, 1, 1, 6, 10, 0, DateTimeKind.Utc), 33),
			new TimeValue(new DateTime(2024, 1, 1, 7, 15, 0, DateTimeKind.Utc), 44),
			new TimeValue(new DateTime(2024, 1, 1, 8, 30, 0, DateTimeKind.Utc), 55),
			new TimeValue(new DateTime(2024, 1, 1, 9, 40, 0, DateTimeKind.Utc), 66),
		];

		using var series = new FileFlexibleTimeSeries(tempDir.FullName, "", config);
		foreach (var record in records)
		{
			series.AddOrUpdate(record);
		}

		Assert.AreEqual(4, series.openFiles.Count);

		series.fileIdleTimeSpan = TimeSpan.FromSeconds(0);
		series.CloseUnusedFiles(null);

		Assert.AreEqual(0, series.openFiles.Count);
	}

	[TestMethod]
	public void ReleaseUnusedCachePages()
	{
		using var tempDir = new TempDirectory();
		var config = new TimeSeriesConfig()
		{
			Interval = Duration.Parse("PT1H"),
			Length = Duration.Parse("P1D")
		};
		TimeValue[] records = [
			new TimeValue(new DateTime(2024, 1, 1, 1, 0, 0, DateTimeKind.Utc), 11),
			new TimeValue(new DateTime(2024, 1, 1, 3, 0, 0, DateTimeKind.Utc), 22),
		];

		using var series = new FileFlexibleTimeSeries(tempDir.FullName, "", config);
		foreach (var record in records)
		{
			series.AddOrUpdate(record);
		}

		Assert.AreEqual(2, series.UsedCachePages);

		series.ReleaseUnusedCachePages();

		Assert.AreEqual(2, series.UsedCachePages);

		series.ReleaseUnusedCachePages();

		Assert.AreEqual(0, series.UsedCachePages);
	}

	[TestMethod]
	public void CreateNoFileForDoNotPersistRecords()
	{
		using var tempDir = new TempDirectory();
		var config = new TimeSeriesConfig()
		{
			Interval = Duration.Parse("P1D"),
			Length = Duration.Parse("P31D")
		};
		using var series = new FileFlexibleTimeSeries(tempDir.FullName, "", config);

		var time = new DateTime(2024, 1, 1, 6, 0, 0, DateTimeKind.Utc);
		series.AddOrUpdate(new TimeValue(time, 0, TimeValueFlags.Provisional), ProcessingFlags.DoNotPersist);
		series.AddOrUpdate(TimeValue.EmptyFor(time), ProcessingFlags.DoNotPersist);

		Assert.AreEqual(0, Directory.GetFiles(tempDir.FullName).Length);
	}

	[TestMethod]
	public void ReadLatestAcrossFilesWithRecordsLongerThanHeader()
	{
		using var tempDir = new TempDirectory();
		// Float64 with min/max values makes a record longer than the file header
		var config = new TimeSeriesConfig()
		{
			StorageType = TimeSeriesStorageType.Float64,
			Interval = Duration.Parse("P1D"),
			Length = Duration.Parse("P31D"),
			HasMinMaxValues = true
		};
		TimeValue[] records = [
			new TimeValue(new DateTime(2024, 1, 1, 6, 0, 0, DateTimeKind.Utc), 1, 0, 2),
			new TimeValue(new DateTime(2024, 1, 1, 7, 0, 0, DateTimeKind.Utc), 3, 2, 4),
			new TimeValue(new DateTime(2024, 1, 2, 6, 0, 0, DateTimeKind.Utc), 5, 4, 6),
			new TimeValue(new DateTime(2024, 1, 2, 7, 0, 0, DateTimeKind.Utc), 7, 6, 8),
		];
		using var series = new FileFlexibleTimeSeries(tempDir.FullName, "", config);
		foreach (var record in records)
		{
			series.AddOrUpdate(record);
		}

		var beforeSecondFile = records[2].Time.AddHours(-1);
		TestHelper.AssertRecordsWithMinMax(records, series.GetLatest(DateTime.MaxValue, 10).ToArray());
		TestHelper.AssertRecordsWithMinMax(records[1..3], series.GetLatest(records[2].Time, 2).ToArray());
		TestHelper.AssertRecordsWithMinMax(records[..2], series.GetLatest(beforeSecondFile, 10).ToArray());
		TestHelper.AssertRecordsWithMinMax(records[..1], series.GetLatest(records[0].Time, 10).ToArray());
	}

	[TestMethod]
	public async Task ReadWhileWritingFromOtherThreads()
	{
		using var tempDir = new TempDirectory();
		var config = new TimeSeriesConfig()
		{
			StorageType = TimeSeriesStorageType.Int32,
			Interval = Duration.Parse("PT1H"),
			Length = Duration.Parse("P31D")
		};
		const int writerCount = 4;
		const int recordsPerWriter = 200;
		var baseTime = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc);
		var endTime = baseTime.AddMinutes(writerCount * recordsPerWriter);
		using var series = new FileFlexibleTimeSeries(tempDir.FullName, "", config);

		var writers = Enumerable.Range(0, writerCount)
			.Select(writer => Task.Run(() =>
			{
				// The writers interleave in time, so files are written out of order
				for (int i = 0; i < recordsPerWriter; i++)
				{
					series.AddOrUpdate(new TimeValue(baseTime.AddMinutes(i * writerCount + writer), i));
				}
			}))
			.ToArray();
		var reader = Task.Run(() =>
		{
			while (!writers.All(writer => writer.IsCompleted))
			{
				_ = series.GetRange(baseTime, endTime).ToList();
				_ = series.GetLatest(endTime, 5).ToList();
			}
		});
		await Task.WhenAll([.. writers, reader]);

		var readRecords = series.GetRange(baseTime, endTime).ToArray();
		Assert.AreEqual(writerCount * recordsPerWriter, readRecords.Length);
		CollectionAssert.AllItemsAreUnique(readRecords.Select(r => r.Time).ToArray());
	}

	private static FileFlexibleTimeSeries CreateSeriesAt(
		TempDirectory tempDir,
		TimeSeriesConfig config,
		DateTime nowUtc) =>
		new(tempDir.FullName, "", config, timeProvider: new FixedTimeProvider(nowUtc));

	private static string[] GetFileNames(TempDirectory tempDir) =>
		Directory.GetFiles(tempDir.FullName)
			.Select(fileName => Path.GetFileName(fileName))
			.Order(StringComparer.Ordinal)
			.ToArray();
}
