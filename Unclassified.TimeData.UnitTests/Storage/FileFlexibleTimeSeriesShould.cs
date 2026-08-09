using Unclassified.TimeData.Storage;
using Unclassified.TimeData.UnitTests.Helpers;

#pragma warning disable IDE0305 // Collection initialization can be simplified

namespace Unclassified.TimeData.UnitTests.Storage;

[TestClass]
public class FileFlexibleTimeSeriesShould
{
	//[TestMethod]
	public void Create()
	{
		using var tempDir = new TempDirectory();
		using (var series = new FileFlexibleTimeSeries(
			tempDir.FullName,
			"test",
			new()
			{
				StorageType = TimeSeriesStorageType.Float64,
				Interval = Duration.Parse("PT15M"),
				Length = Duration.Parse("P1D"),
				HasMinMaxValues = false
			}))
		{
		}

		string fileName = Path.Combine(tempDir.FullName, "test.db");
		byte[] bytes = File.ReadAllBytes(fileName);
		// TODO: Compare to test sample
	}

	//[TestMethod]
	public void Open()
	{
		using var tempDir = new TempDirectory();
		string fileName = Path.Combine(tempDir.FullName, "test.db");
		// TODO: Write from test sample
		File.WriteAllBytes(fileName, []);

		//using var series = new FileFlexibleTimeSeries(tempDir.FullName, "test");

		//Assert.AreEqual(Duration.Parse("PT5M"), series.Config.Interval);
		//Assert.AreEqual(Duration.Parse("P2D"), series.Config.Length);
		//Assert.IsFalse(series.Config.HasMinMaxValues);
	}

	[TestMethod]
	public void RejectInvalidConfig()
	{
		// TODO: This is almost the same as in FixedTimeSeriesShould
		using var tempDir = new TempDirectory();
		Assert.ThrowsException<ArgumentException>(() =>
		{
			using var series = new FileFlexibleTimeSeries(tempDir.FullName, "test", new()
			{
				StorageType = TimeSeriesStorageType.None,
				Interval = Duration.Parse("PT5M"),
				Length = Duration.Parse("PT1H")
			});
		});
		Assert.ThrowsException<ArgumentOutOfRangeException>(() =>
		{
			using var series = new FileFlexibleTimeSeries(tempDir.FullName, "test", new()
			{
				StorageType = TimeSeriesStorageType.Int16,
				StorageFactor = 0,
				Interval = Duration.Parse("PT5M"),
				Length = Duration.Parse("PT1H")
			});
		});
		Assert.ThrowsException<ArgumentOutOfRangeException>(() =>
		{
			using var series = new FileFlexibleTimeSeries(tempDir.FullName, "test", new()
			{
				StorageType = TimeSeriesStorageType.Int16,
				StorageFactor = -1,
				Interval = Duration.Parse("PT5M"),
				Length = Duration.Parse("PT1H")
			});
		});
		Assert.ThrowsException<ArgumentException>(() =>
		{
			using var series = new FileFlexibleTimeSeries(tempDir.FullName, "test", new()
			{
				StorageType = TimeSeriesStorageType.Int16,
				Interval = Duration.Parse("-PT5M"),
				Length = Duration.Parse("PT1H")
			});
		});
		Assert.ThrowsException<ArgumentException>(() =>
		{
			using var series = new FileFlexibleTimeSeries(tempDir.FullName, "test", new()
			{
				StorageType = TimeSeriesStorageType.Int16,
				Interval = Duration.Parse("PT5M"),
				Length = Duration.Parse("-PT1H")
			});
		});

		// Interval too long
		Assert.ThrowsException<ArgumentException>(() =>
		{
			using var series = new FileFlexibleTimeSeries(tempDir.FullName, "test", new()
			{
				Interval = Duration.Parse("P2M"),
				Length = Duration.Parse("P1Y")
			});
		});
		Assert.ThrowsException<ArgumentException>(() =>
		{
			using var series = new FileFlexibleTimeSeries(tempDir.FullName, "test", new()
			{
				Interval = Duration.Parse("P1M11D"),
				Length = Duration.Parse("P1Y")
			});
		});
		Assert.ThrowsException<ArgumentException>(() =>
		{
			using var series = new FileFlexibleTimeSeries(tempDir.FullName, "test", new()
			{
				Interval = Duration.Parse("P41D"),
				Length = Duration.Parse("P1Y")
			});
		});
	}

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
			Interval = Duration.Parse("P1D"),
			Length = Duration.Parse("P31D"),
			HasMinMaxValues = true
		};
		TimeValue[] records = [
			new TimeValue(new DateTime(2024, 1, 1, 6, 0, 0, DateTimeKind.Utc), 12, 10, 16),
			new TimeValue(new DateTime(2024, 1, 1, 6, 15, 0, DateTimeKind.Utc), 34, 31, 35),
		];

		using var series = new FileFlexibleTimeSeries(tempDir.FullName, "", config);

		Assert.AreEqual(storageType, series.Config.StorageType);
		Assert.AreEqual(1, series.Config.StorageFactor);
		Assert.IsTrue(series.Config.HasMinMaxValues);

		foreach (var record in records)
		{
			series.AddOrUpdate(record);
		}

		TestHelper.AssertRecordWithMinMax(records[0], series.Get(records[0].Time));
		TestHelper.AssertRecordWithMinMax(records[1], series.Get(records[1].Time));
	}

	[TestMethod]
	public void WriteAndReadWithFlags()
	{
		using var tempDir = new TempDirectory();
		var config = new TimeSeriesConfig()
		{
			StorageType = TimeSeriesStorageType.Int16,
			Interval = Duration.Parse("P1D"),
			Length = Duration.Parse("P31D"),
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

		using var series = new FileFlexibleTimeSeries(tempDir.FullName, "", config);

		foreach (var record in records)
		{
			series.AddOrUpdate(record);
		}

		TestHelper.AssertRecord(records[0], series.Get(records[0].Time));
		TestHelper.AssertRecord(records[1], series.Get(records[1].Time));
		TestHelper.AssertRecord(records[2], series.Get(records[2].Time));

		Assert.AreNotEqual(
			new TimeValue(new DateTime(2024, 1, 1, 6, 20, 0, DateTimeKind.Utc), 56),
			series.Get(records[2].Time));
	}

	[TestMethod]
	public void WriteAndReadRangeWithOverwrite()
	{
		using var tempDir = new TempDirectory();
		TimeValue[] records = [
			new TimeValue(new DateTime(2024, 1, 1, 6, 0, 0, DateTimeKind.Utc), 11),
			new TimeValue(new DateTime(2024, 1, 1, 6, 5, 0, DateTimeKind.Utc), 22),
			new TimeValue(new DateTime(2024, 1, 2, 6, 10, 0, DateTimeKind.Utc), 33),
			new TimeValue(new DateTime(2024, 1, 1, 6, 5, 0, DateTimeKind.Utc), 44),
			new TimeValue(new DateTime(2024, 1, 2, 6, 10, 0, DateTimeKind.Utc), 0, TimeValueFlags.EmptyRecord),
			new TimeValue(new DateTime(2024, 1, 2, 6, 40, 0, DateTimeKind.Utc), 66),
		];

		using var series = new FileFlexibleTimeSeries(
			tempDir.FullName,
			"",
			new()
			{
				StorageType = TimeSeriesStorageType.Int16,
				Interval = Duration.Parse("PT5H"),
				Length = Duration.Parse("P1D")
			});

		foreach (var record in records)
		{
			series.AddOrUpdate(record);
		}

		var readRecords = series.GetRange(
			new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc),
			new DateTime(2024, 1, 3, 0, 0, 0, DateTimeKind.Utc)).ToArray();

		Assert.AreEqual(3, readRecords.Length);
		TestHelper.AssertRecords([
			records[0],
			records[3],
			records[5]
		], readRecords);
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
	public void WriteAndReadRange()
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
			new TimeValue(new DateTime(2024, 1, 1, 6, 10, 0, DateTimeKind.Utc), 33),
			new TimeValue(new DateTime(2024, 1, 1, 6, 15, 0, DateTimeKind.Utc), 44),
			new TimeValue(new DateTime(2024, 1, 1, 6, 30, 0, DateTimeKind.Utc), 55),
			new TimeValue(new DateTime(2024, 1, 1, 6, 40, 0, DateTimeKind.Utc), 66),
		];

		using var series = new FileFlexibleTimeSeries(tempDir.FullName, "", config);

		foreach (var record in records)
		{
			series.AddOrUpdate(record);
		}

		// Read full range
		var readRecords = series.GetRange(DateTime.MinValue, DateTime.MaxValue).ToArray();

		Assert.AreEqual(records.Length, readRecords.Length);
		TestHelper.AssertRecords(records, readRecords);

		// Read full range
		readRecords = series.GetRange(
			new DateTime(2024, 1, 1, 5, 0, 0, DateTimeKind.Utc),
			new DateTime(2024, 1, 1, 7, 0, 0, DateTimeKind.Utc)).ToArray();

		Assert.AreEqual(records.Length, readRecords.Length);
		TestHelper.AssertRecords(records, readRecords);

		// Read start
		readRecords = series.GetRange(
			new DateTime(2024, 1, 1, 5, 0, 0, DateTimeKind.Utc),
			new DateTime(2024, 1, 1, 6, 15, 0, DateTimeKind.Utc)).ToArray();

		Assert.AreEqual(4, readRecords.Length);
		TestHelper.AssertRecords(records[..4], readRecords);

		// Read end
		readRecords = series.GetRange(
			new DateTime(2024, 1, 1, 6, 30, 0, DateTimeKind.Utc),
			new DateTime(2024, 1, 1, 7, 0, 0, DateTimeKind.Utc)).ToArray();

		Assert.AreEqual(2, readRecords.Length);
		TestHelper.AssertRecords(records[4..], readRecords);

		// Read middle
		readRecords = series.GetRange(
			new DateTime(2024, 1, 1, 6, 10, 0, DateTimeKind.Utc),
			new DateTime(2024, 1, 1, 6, 30, 0, DateTimeKind.Utc)).ToArray();

		Assert.AreEqual(3, readRecords.Length);
		TestHelper.AssertRecords(records[2..5], readRecords);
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
	[DataRow("PT0.0000001S", "yyyy-MM-dd'T'HH-mm-ss-fffffff")]
	[DataRow("PT0.000001S", "yyyy-MM-dd'T'HH-mm-ss-ffffff")]
	[DataRow("PT0.001S", "yyyy-MM-dd'T'HH-mm-ss-fff")]
	[DataRow("PT1S", "yyyy-MM-dd'T'HH-mm-ss")]
	[DataRow("PT1M", "yyyy-MM-dd'T'HH-mm")]
	[DataRow("PT2M", "yyyy-MM-dd'T'HH-mm")]
	[DataRow("PT1H", "yyyy-MM-dd'T'HH")]
	[DataRow("P1D", "yyyy-MM-dd")]
	[DataRow("P1M", "yyyy-MM")]
	public void CreateFilesWithCorrectTimePattern(string intervalStr, string fileNameTimePattern)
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
		string fileName = record.Time.ToString(fileNameTimePattern);

		Assert.IsFalse(File.Exists(Path.Combine(tempDir.FullName, fileName + ".db")));

		series.AddOrUpdate(record);
		series.Flush();

		Assert.IsTrue(File.Exists(Path.Combine(tempDir.FullName, fileName + ".db")));
	}

	[TestMethod]
	public void WriteAndReadLatest()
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
			new TimeValue(new DateTime(2024, 1, 1, 7, 10, 0, DateTimeKind.Utc), 33),
			new TimeValue(new DateTime(2024, 1, 1, 9, 15, 0, DateTimeKind.Utc), 44),
			new TimeValue(new DateTime(2024, 1, 1, 20, 30, 0, DateTimeKind.Utc), 55),
			new TimeValue(new DateTime(2024, 1, 1, 20, 40, 0, DateTimeKind.Utc), 66),
		];

		using var series = new FileFlexibleTimeSeries(tempDir.FullName, "", config);

		foreach (var record in records)
		{
			series.AddOrUpdate(record);
		}

		var readRecords = series.GetLatest(new DateTime(2024, 1, 1, 6, 0, 0, DateTimeKind.Utc), 3).ToArray();

		Assert.AreEqual(1, readRecords.Length);
		TestHelper.AssertRecords([records[0]], readRecords);

		readRecords = series.GetLatest(new DateTime(2024, 1, 1, 6, 2, 30, DateTimeKind.Utc), 1).ToArray();

		Assert.AreEqual(1, readRecords.Length);
		TestHelper.AssertRecords([records[0]], readRecords);

		readRecords = series.GetLatest(new DateTime(2024, 1, 1, 6, 5, 0, DateTimeKind.Utc), 1).ToArray();

		Assert.AreEqual(1, readRecords.Length);
		TestHelper.AssertRecords([records[1]], readRecords);

		readRecords = series.GetLatest(new DateTime(2024, 1, 1, 20, 31, 0, DateTimeKind.Utc), 10).ToArray();

		Assert.AreEqual(5, readRecords.Length);
		TestHelper.AssertRecords([records[0], records[1], records[2], records[3], records[4]], readRecords);

		readRecords = series.GetLatest(new DateTime(2024, 1, 2, 0, 0, 0, DateTimeKind.Utc), 2).ToArray();

		Assert.AreEqual(2, readRecords.Length);
		TestHelper.AssertRecords([records[4], records[5]], readRecords);

		readRecords = series.GetLatest(new DateTime(2024, 1, 1, 3, 0, 0, DateTimeKind.Utc), 1).ToArray();

		Assert.AreEqual(0, readRecords.Length);

		readRecords = series.GetLatest(DateTime.MinValue, 1).ToArray();

		Assert.AreEqual(0, readRecords.Length);

		readRecords = series.GetLatest(DateTime.MaxValue, 1).ToArray();

		Assert.AreEqual(1, readRecords.Length);
		TestHelper.AssertRecords([records[^1]], readRecords);

		readRecords = series.GetLatest(DateTime.MaxValue, 100).ToArray();

		Assert.AreEqual(records.Length, readRecords.Length);
		TestHelper.AssertRecords(records, readRecords);

		readRecords = series.GetLatest(DateTime.MaxValue, 0).ToArray();

		Assert.AreEqual(0, readRecords.Length);
	}

	[TestMethod]
	public void WriteAndReadFirst()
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
			new TimeValue(new DateTime(2024, 1, 1, 7, 10, 0, DateTimeKind.Utc), 33),
			new TimeValue(new DateTime(2024, 1, 1, 9, 15, 0, DateTimeKind.Utc), 44),
			new TimeValue(new DateTime(2024, 1, 1, 20, 30, 0, DateTimeKind.Utc), 55),
			new TimeValue(new DateTime(2024, 1, 1, 20, 40, 0, DateTimeKind.Utc), 66),
		];

		using var series = new FileFlexibleTimeSeries(tempDir.FullName, "", config);

		foreach (var record in records)
		{
			series.AddOrUpdate(record);
		}

		var readRecords = series.GetFirst(new DateTime(2024, 1, 1, 3, 0, 0, DateTimeKind.Utc), 1).ToArray();

		Assert.AreEqual(1, readRecords.Length);
		TestHelper.AssertRecords([records[0]], readRecords);

		readRecords = series.GetFirst(new DateTime(2024, 1, 1, 6, 0, 0, DateTimeKind.Utc), 1).ToArray();

		Assert.AreEqual(1, readRecords.Length);
		TestHelper.AssertRecords([records[0]], readRecords);

		readRecords = series.GetFirst(new DateTime(2024, 1, 1, 6, 2, 30, DateTimeKind.Utc), 4).ToArray();

		Assert.AreEqual(4, readRecords.Length);
		TestHelper.AssertRecords([records[1], records[2], records[3], records[4]], readRecords);

		readRecords = series.GetFirst(new DateTime(2024, 1, 1, 6, 5, 0, DateTimeKind.Utc), 1).ToArray();

		Assert.AreEqual(1, readRecords.Length);
		TestHelper.AssertRecords([records[1]], readRecords);

		readRecords = series.GetFirst(new DateTime(2024, 1, 2, 0, 0, 0, DateTimeKind.Utc), 2).ToArray();

		Assert.AreEqual(0, readRecords.Length);

		readRecords = series.GetFirst(DateTime.MaxValue, 1).ToArray();

		Assert.AreEqual(0, readRecords.Length);

		readRecords = series.GetFirst(DateTime.MinValue, 1).ToArray();

		Assert.AreEqual(1, readRecords.Length);
		TestHelper.AssertRecords([records[0]], readRecords);

		// Also require to reopen existing files
		series.CloseFiles();

		readRecords = series.GetFirst(DateTime.MinValue, 100).ToArray();

		Assert.AreEqual(records.Length, readRecords.Length);
		TestHelper.AssertRecords(records, readRecords);

		readRecords = series.GetFirst(DateTime.MinValue, 0).ToArray();

		Assert.AreEqual(0, readRecords.Length);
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
		// This test must not run around a day wrap or it might fail
		if (DateTime.Now.TimeOfDay > TimeSpan.FromHours(24) - TimeSpan.FromSeconds(5))
			Thread.Sleep(TimeSpan.FromSeconds(6));

		var config = new TimeSeriesConfig()
		{
			StorageType = TimeSeriesStorageType.Int16,
			Interval = Duration.Parse("P1D"),
			Length = Duration.Parse("P5D"),
		};
		TimeValue[] records = [
			new TimeValue(DateTime.UtcNow.Date.AddDays(-7).AddHours(5), 11),
			new TimeValue(DateTime.UtcNow.Date.AddDays(-6).AddHours(7), 22),
			new TimeValue(DateTime.UtcNow.Date.AddDays(-5).AddHours(5), 33),
			new TimeValue(DateTime.UtcNow.Date.AddDays(-4).AddHours(5), 44),
			new TimeValue(DateTime.UtcNow.Date.AddDays(-3).AddHours(5), 55),
			new TimeValue(DateTime.UtcNow.Date.AddDays(-2).AddHours(5), 66),
		];

		using var series = new FileFlexibleTimeSeries(tempDir.FullName, "", config);

		foreach (var record in records)
		{
			series.AddOrUpdate(record);
		}

		series.PurgeFiles();

		Assert.AreEqual(4, Directory.GetFiles(tempDir.FullName).Length);

		var readRecords = series.GetRange(
			DateTime.UtcNow.Date.AddDays(-8),
			DateTime.UtcNow).ToArray();

		Assert.AreEqual(4, readRecords.Length);
		TestHelper.AssertRecords(records[2..], readRecords);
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
			new TimeValue(DateTime.UtcNow.Date.AddDays(-20).AddHours(5), 11),
			new TimeValue(DateTime.UtcNow.Date.AddDays(-10).AddHours(7), 22),
		];

		using var series = new FileFlexibleTimeSeries(tempDir.FullName, "", config);

		foreach (var record in records)
		{
			series.AddOrUpdate(record);
		}

		series.PurgeFiles();

		CollectionAssert.AreEqual(
			new[]
			{
				DateTime.UtcNow.Date.AddDays(-10).ToString("yyyy-MM-dd") + ".db",
			},
			Directory.GetFiles(tempDir.FullName).Select(f => Path.GetFileName(f)!).ToArray());

		var readRecords = series.GetLatest(DateTime.UtcNow, 1).ToArray();

		TestHelper.AssertRecords(records[1..], readRecords);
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
		var latestTime = DateTime.UtcNow.Date.AddDays(-10).AddHours(7);
		TimeValue[] records = [
			new TimeValue(DateTime.UtcNow.Date.AddDays(-20).AddHours(5), 11),
			new TimeValue(latestTime, 22),
		];

		using var series = new FileFlexibleTimeSeries(tempDir.FullName, "", config);

		foreach (var record in records)
		{
			series.AddOrUpdate(record);
		}
		// The newest file now only contains a tombstone, so the older file holds the latest record
		series.AddOrUpdate(TimeValue.EmptyFor(latestTime));

		series.PurgeFiles();

		CollectionAssert.AreEqual(
			new[]
			{
				DateTime.UtcNow.Date.AddDays(-20).ToString("yyyy-MM-dd") + ".db",
			},
			Directory.GetFiles(tempDir.FullName).Select(f => Path.GetFileName(f)!).ToArray());

		var readRecords = series.GetLatest(DateTime.UtcNow, 1).ToArray();

		TestHelper.AssertRecords(records[..1], readRecords);
	}

	[TestMethod]
	public void PurgeFilesRemovesCachedFileNames()
	{
		using var tempDir = new TempDirectory();
		// This test must not run around a day wrap or it might fail
		if (DateTime.Now.TimeOfDay > TimeSpan.FromHours(24) - TimeSpan.FromSeconds(5))
			Thread.Sleep(TimeSpan.FromSeconds(6));

		var config = new TimeSeriesConfig()
		{
			StorageType = TimeSeriesStorageType.Int16,
			Interval = Duration.Parse("P1D"),
			Length = Duration.Parse("P5D"),
		};
		TimeValue[] records = [
			new TimeValue(DateTime.UtcNow.Date.AddDays(-7).AddHours(5), 11),
			new TimeValue(DateTime.UtcNow.Date.AddDays(-6).AddHours(7), 22),
			new TimeValue(DateTime.UtcNow.Date.AddDays(-5).AddHours(5), 33),
		];

		using var series = new FileFlexibleTimeSeries(tempDir.FullName, "", config);

		foreach (var record in records)
		{
			series.AddOrUpdate(record);
		}

		// Read beyond the oldest file so that the missing file fills the file name cache
		_ = series.GetRange(DateTime.UtcNow.Date.AddDays(-9), DateTime.UtcNow).ToArray();

		CollectionAssert.AreEqual(
			new[]
			{
				DateTime.UtcNow.Date.AddDays(-7).ToString("yyyy-MM-dd") + ".db",
				DateTime.UtcNow.Date.AddDays(-6).ToString("yyyy-MM-dd") + ".db",
				DateTime.UtcNow.Date.AddDays(-5).ToString("yyyy-MM-dd") + ".db",
			},
			series.cachedFileNames?.ToArray());

		series.PurgeFiles();

		CollectionAssert.AreEqual(
			new[]
			{
				DateTime.UtcNow.Date.AddDays(-5).ToString("yyyy-MM-dd") + ".db",
			},
			series.cachedFileNames?.ToArray());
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
	public void OptimizeSorted()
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

		Assert.IsTrue(fileSizeAfterOptimize == fileSizeBeforeOptimize);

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
	// Time zone with DST offset 1h
	[DataRow("PT5M", "P1D", "Europe/Berlin", DateTimeKind.Local)]
	[DataRow("PT5M", "P1D", "Europe/Berlin", DateTimeKind.Unspecified)]
	[DataRow("PT5M", "P1D", "Europe/Berlin", DateTimeKind.Utc)]
	[DataRow("PT1H", "P1D", "Europe/Berlin", DateTimeKind.Local)]
	[DataRow("PT1H", "P1D", "Europe/Berlin", DateTimeKind.Unspecified)]
	[DataRow("PT1H", "P1D", "Europe/Berlin", DateTimeKind.Utc)]
	[DataRow("PT3H", "P1D", "Europe/Berlin", DateTimeKind.Local)]
	[DataRow("PT3H", "P1D", "Europe/Berlin", DateTimeKind.Unspecified)]
	[DataRow("PT3H", "P1D", "Europe/Berlin", DateTimeKind.Utc)]
	[DataRow("P1D", "P10D", "Europe/Berlin", DateTimeKind.Local)]
	[DataRow("P1D", "P10D", "Europe/Berlin", DateTimeKind.Unspecified)]
	[DataRow("P1D", "P10D", "Europe/Berlin", DateTimeKind.Utc)]
	// Time zone without DST
	[DataRow("P1D", "P10D", "Asia/Singapore", DateTimeKind.Local)]
	[DataRow("P1D", "P10D", "Asia/Singapore", DateTimeKind.Unspecified)]
	[DataRow("P1D", "P10D", "Asia/Singapore", DateTimeKind.Utc)]
	// No local time zone
	[DataRow("P1D", "P10D", "Etc/UTC", DateTimeKind.Local)]
	[DataRow("P1D", "P10D", "Etc/UTC", DateTimeKind.Unspecified)]
	[DataRow("P1D", "P10D", "Etc/UTC", DateTimeKind.Utc)]
	public void WriteAndReadWithTimeZone(
		string interval,
		string length,
		string timeZoneId,
		DateTimeKind kind)
	{
		using var tempDir = new TempDirectory();
		var timeZone = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
		var config = new TimeSeriesConfig()
		{
			StorageType = TimeSeriesStorageType.Float64,
			Interval = Duration.Parse(interval),
			Length = Duration.Parse(length),
			TimeZone = timeZone
		};
		var time = new DateTime(2024, 1, 10, 7, 0, 0, kind);

		using var series = new FileFlexibleTimeSeries(tempDir.FullName, "test.", config);

		series.AddOrUpdate(new TimeValue(time, 123.45));

		var recordUtc = new TimeValue(time, 123.45).ToUniversalTime(timeZone);
		var readRecord = series.Get(time);
		TestHelper.AssertRecord(recordUtc, readRecord);
		Assert.AreEqual(DateTimeKind.Utc, readRecord.Time.Kind);
	}

	[TestMethod]
	public void ChangeLength()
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

		using var series = new FileFlexibleTimeSeries(tempDir.FullName, "", config);
		foreach (var record in records)
		{
			series.AddOrUpdate(record);
		}

		series.ChangeLength(Duration.Parse("P2D"));

		Assert.AreEqual(Duration.Parse("P2D"), series.Config.Length);

		var readRecords = series.GetRange(DateTime.MinValue, DateTime.MaxValue).ToArray();
		Assert.AreEqual(records.Length, readRecords.Length);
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
	public void EmitButNotStoreWithDoNotPersist()
	{
		using var tempDir = new TempDirectory();
		var config = new TimeSeriesConfig()
		{
			Interval = Duration.Parse("P1D"),
			Length = Duration.Parse("P31D")
		};
		using var series = new FileFlexibleTimeSeries(tempDir.FullName, "", config);

		var captured = new List<TimeValue>();
		series.RecordAdded += (sender, record) => captured.Add(record);

		var record = new TimeValue(new DateTime(2024, 1, 1, 6, 0, 0, DateTimeKind.Utc), 42);
		series.AddOrUpdate(record, ProcessingFlags.DoNotPersist);

		// The event was raised
		Assert.AreEqual(1, captured.Count);
		TestHelper.AssertRecord(record, captured[0]);

		// But nothing was written: not readable and no file created
		TestHelper.AssertRecord(TimeValue.Empty, series.Get(record.Time));
		Assert.AreEqual(0, Directory.GetFiles(tempDir.FullName).Length);
	}

	[TestMethod]
	public void EmitAndRevokeRunningValueWithoutPersisting()
	{
		using var tempDir = new TempDirectory();
		var config = new TimeSeriesConfig()
		{
			Interval = Duration.Parse("P1D"),
			Length = Duration.Parse("P31D")
		};
		using var series = new FileFlexibleTimeSeries(tempDir.FullName, "", config);

		var captured = new List<TimeValue>();
		series.RecordAdded += (sender, record) => captured.Add(record);

		var time = new DateTime(2024, 1, 1, 6, 0, 0, DateTimeKind.Utc);
		// Emit a provisional running value, then revoke it (the duration-calc pattern)
		series.AddOrUpdate(new TimeValue(time, 0, TimeValueFlags.Provisional), ProcessingFlags.DoNotPersist);
		series.AddOrUpdate(TimeValue.EmptyFor(time), ProcessingFlags.DoNotPersist);

		// Both emissions raised an event, including the revoking empty record
		Assert.AreEqual(2, captured.Count);
		Assert.IsTrue(captured[0].IsProvisional);
		Assert.IsTrue(captured[1].IsEmpty);

		// Neither was persisted
		TestHelper.AssertRecord(TimeValue.Empty, series.Get(time));
		Assert.AreEqual(0, Directory.GetFiles(tempDir.FullName).Length);
	}

	[TestMethod]
	public void BufferDoNotPersistRecord()
	{
		using var tempDir = new TempDirectory();
		var config = new TimeSeriesConfig()
		{
			Interval = Duration.Parse("P1D"),
			Length = Duration.Parse("P31D")
		};
		using var series = new FileFlexibleTimeSeries(tempDir.FullName, "", config);

		var captured = new List<TimeValue>();
		int bufferStartCount = 0;
		int bufferEndCount = 0;
		series.RecordAdded += (sender, record) => captured.Add(record);
		series.BufferedRecordsStart += (sender, e) => bufferStartCount++;
		series.BufferedRecordsEnd += (sender, e) => bufferEndCount++;

		var persistedTime = new DateTime(2024, 1, 1, 6, 0, 0, DateTimeKind.Utc);
		var transientTime = new DateTime(2024, 1, 2, 6, 0, 0, DateTimeKind.Utc);

		series.BufferRecordAddedEvent = true;
		series.AddOrUpdate(new TimeValue(persistedTime, 10));
		series.AddOrUpdate(new TimeValue(transientTime, 20), ProcessingFlags.DoNotPersist);

		// Nothing raised yet while buffering
		Assert.AreEqual(0, captured.Count);

		series.BufferRecordAddedEvent = false;

		// Both records were delivered, wrapped in one buffer bracket
		Assert.AreEqual(2, captured.Count);
		Assert.AreEqual(1, bufferStartCount);
		Assert.AreEqual(1, bufferEndCount);

		// Only the normal record was persisted
		TestHelper.AssertRecord(new TimeValue(persistedTime, 10), series.Get(persistedTime));
		TestHelper.AssertRecord(TimeValue.Empty, series.Get(transientTime));
	}

	[TestMethod]
	public void StillValidateDoNotPersistRecord()
	{
		using var tempDir = new TempDirectory();
		var config = new TimeSeriesConfig()
		{
			Interval = Duration.Parse("P1D"),
			Length = Duration.Parse("P31D")
		};
		using var series = new FileFlexibleTimeSeries(tempDir.FullName, "", config);

		Assert.ThrowsException<InvalidOperationException>(() => series.AddOrUpdate(
			new TimeValue(new DateTime(2024, 1, 1, 6, 0, 0, DateTimeKind.Utc), double.NaN),
			ProcessingFlags.DoNotPersist));
	}

	[TestMethod]
	public void DeduplicateBufferedRecordsByTime()
	{
		using var tempDir = new TempDirectory();
		var config = new TimeSeriesConfig()
		{
			Interval = Duration.Parse("P1D"),
			Length = Duration.Parse("P31D")
		};
		using var series = new FileFlexibleTimeSeries(tempDir.FullName, "", config);

		var captured = new List<TimeValue>();
		series.RecordAdded += (sender, record) => captured.Add(record);

		var time1 = new DateTime(2024, 1, 1, 6, 0, 0, DateTimeKind.Utc);
		var time2 = new DateTime(2024, 1, 2, 6, 0, 0, DateTimeKind.Utc);
		var time3 = new DateTime(2024, 1, 3, 6, 0, 0, DateTimeKind.Utc);

		series.BufferRecordAddedEvent = true;
		series.AddOrUpdate(new TimeValue(time1, 10));
		series.AddOrUpdate(new TimeValue(time2, 20));
		series.AddOrUpdate(new TimeValue(time3, 30));
		// Revisit the earlier times, in a different order than they first appeared
		series.AddOrUpdate(new TimeValue(time2, 21));
		series.AddOrUpdate(new TimeValue(time1, 11));
		series.AddOrUpdate(new TimeValue(time1, 12));
		series.BufferRecordAddedEvent = false;

		// One event per distinct time, carrying the last value, ordered by first appearance
		Assert.AreEqual(3, captured.Count);
		TestHelper.AssertRecord(new TimeValue(time1, 12), captured[0]);
		TestHelper.AssertRecord(new TimeValue(time2, 21), captured[1]);
		TestHelper.AssertRecord(new TimeValue(time3, 30), captured[2]);

		// A second batch starts from an empty buffer and does not resolve times of the first one
		captured.Clear();
		series.BufferRecordAddedEvent = true;
		series.AddOrUpdate(new TimeValue(time3, 31));
		series.AddOrUpdate(new TimeValue(time1, 13));
		series.AddOrUpdate(new TimeValue(time3, 32));
		series.BufferRecordAddedEvent = false;

		Assert.AreEqual(2, captured.Count);
		TestHelper.AssertRecord(new TimeValue(time3, 32), captured[0]);
		TestHelper.AssertRecord(new TimeValue(time1, 13), captured[1]);
	}

	[TestMethod]
	public void DetectDirectSelfCycleInRecordPropagation()
	{
		using var tempDir = new TempDirectory();
		var config = new TimeSeriesConfig()
		{
			Interval = Duration.Parse("P1D"),
			Length = Duration.Parse("P31D")
		};
		using var series = new FileFlexibleTimeSeries(tempDir.FullName, "self", config);

		series.RecordAdded += (sender, record) =>
		{
			// A handler that writes back into the same series it is subscribed to is a cycle.
			// The value cap is a safety net so a broken guard fails as a bounded recursion here
			// rather than a test-process-killing stack overflow.
			if (record.Value < 100)
				series.AddOrUpdate(new TimeValue(record.Time, record.Value + 1), ProcessingFlags.DoNotPersist);
		};

		var t = new DateTime(2024, 1, 1, 6, 0, 0, DateTimeKind.Utc);
		var ex = Assert.ThrowsException<CyclicSeriesDependencyException>(
			() => series.AddOrUpdate(new TimeValue(t, 1)));

		// The reported cycle is the same series re-entered
		Assert.AreEqual(2, ex.Cycle.Count);
		Assert.AreSame(series, ex.Cycle[0]);
		Assert.AreSame(series, ex.Cycle[^1]);
	}

	[TestMethod]
	public void DetectIndirectCycleAcrossSeriesAndReportThePath()
	{
		using var tempDir = new TempDirectory();
		var config = new TimeSeriesConfig()
		{
			Interval = Duration.Parse("P1D"),
			Length = Duration.Parse("P31D")
		};
		using var seriesA = new FileFlexibleTimeSeries(tempDir.FullName, "A", config);
		using var seriesB = new FileFlexibleTimeSeries(tempDir.FullName, "B", config);

		// A -> B -> A
		seriesA.RecordAdded += (sender, record) =>
			seriesB.AddOrUpdate(new TimeValue(record.Time, record.Value), ProcessingFlags.DoNotPersist);
		seriesB.RecordAdded += (sender, record) =>
			seriesA.AddOrUpdate(new TimeValue(record.Time, record.Value), ProcessingFlags.DoNotPersist);

		var t = new DateTime(2024, 1, 1, 6, 0, 0, DateTimeKind.Utc);
		var ex = Assert.ThrowsException<CyclicSeriesDependencyException>(
			() => seriesA.AddOrUpdate(new TimeValue(t, 1)));

		CollectionAssert.AreEqual(new[] { seriesA, seriesB, seriesA }, ex.Cycle.ToArray());
	}

	[TestMethod]
	public void DetectCycleThatPropagatesThroughBufferedFlushes()
	{
		using var tempDir = new TempDirectory();
		var config = new TimeSeriesConfig()
		{
			Interval = Duration.Parse("P1D"),
			Length = Duration.Parse("P31D")
		};
		using var seriesA = new FileFlexibleTimeSeries(tempDir.FullName, "A", config);
		using var seriesB = new FileFlexibleTimeSeries(tempDir.FullName, "B", config);

		// A -> B -> A, but each hop defers propagation to a buffered flush (the path aggregators
		// take) instead of an immediate raise. Detection must still fire, because the flush is what
		// re-enters the chain.
		seriesA.RecordAdded += (sender, record) =>
		{
			seriesB.BufferRecordAddedEvent = true;
			seriesB.AddOrUpdate(new TimeValue(record.Time, record.Value), ProcessingFlags.DoNotPersist);
			seriesB.BufferRecordAddedEvent = false;
		};
		seriesB.RecordAdded += (sender, record) =>
		{
			seriesA.BufferRecordAddedEvent = true;
			seriesA.AddOrUpdate(new TimeValue(record.Time, record.Value), ProcessingFlags.DoNotPersist);
			seriesA.BufferRecordAddedEvent = false;
		};

		var t = new DateTime(2024, 1, 1, 6, 0, 0, DateTimeKind.Utc);
		var ex = Assert.ThrowsException<CyclicSeriesDependencyException>(
			() => seriesA.AddOrUpdate(new TimeValue(t, 1)));

		CollectionAssert.AreEqual(new[] { seriesA, seriesB, seriesA }, ex.Cycle.ToArray());
	}

	[TestMethod]
	public void AllowSameSeriesWrittenTwiceSequentiallyInOnePropagation()
	{
		using var tempDir = new TempDirectory();
		var config = new TimeSeriesConfig()
		{
			Interval = Duration.Parse("P1D"),
			Length = Duration.Parse("P31D")
		};
		using var source = new FileFlexibleTimeSeries(tempDir.FullName, "S", config);
		using var downstream = new FileFlexibleTimeSeries(tempDir.FullName, "D", config);

		// A diamond: one source event fans out to two handlers that both write the same downstream
		// series. The two writes are sequential, not nested, so this must not read as a cycle.
		int downstreamWrites = 0;
		downstream.RecordAdded += (sender, record) => downstreamWrites++;
		source.RecordAdded += (sender, record) =>
			downstream.AddOrUpdate(new TimeValue(record.Time, 1), ProcessingFlags.DoNotPersist);
		source.RecordAdded += (sender, record) =>
			downstream.AddOrUpdate(new TimeValue(record.Time, 2), ProcessingFlags.DoNotPersist);

		var t = new DateTime(2024, 1, 1, 6, 0, 0, DateTimeKind.Utc);
		source.AddOrUpdate(new TimeValue(t, 10));

		Assert.AreEqual(2, downstreamWrites);
	}

	[TestMethod]
	public void BufferRecordsAddedFromConcurrentThreads()
	{
		using var tempDir = new TempDirectory();
		var config = new TimeSeriesConfig()
		{
			Interval = Duration.Parse("P1D"),
			Length = Duration.Parse("P31D")
		};
		using var series = new FileFlexibleTimeSeries(tempDir.FullName, "", config);

		var captured = new List<TimeValue>();
		series.RecordAdded += (sender, record) => captured.Add(record);

		const int threadCount = 4;
		const int recordsPerThread = 250;
		var baseTime = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc);

		series.BufferRecordAddedEvent = true;
		var tasks = new Task[threadCount];
		for (int t = 0; t < threadCount; t++)
		{
			int threadIndex = t;
			tasks[t] = Task.Run(() =>
			{
				for (int i = 0; i < recordsPerThread; i++)
				{
					// Distinct time per record across all threads, so nothing is de-duplicated.
					// DoNotPersist keeps the file lock out of the way so the contention lands on
					// the event buffer, which is what this test covers.
					var time = baseTime.AddSeconds(threadIndex * recordsPerThread + i);
					series.AddOrUpdate(new TimeValue(time, i), ProcessingFlags.DoNotPersist);
				}
			});
		}
		Task.WaitAll(tasks);
		series.BufferRecordAddedEvent = false;

		Assert.AreEqual(threadCount * recordsPerThread, captured.Count);
		Assert.AreEqual(threadCount * recordsPerThread, captured.Select(r => r.Time).Distinct().Count());
	}

	[TestMethod]
	public void RejectDirectSelfDependencyEdge()
	{
		using var tempDir = new TempDirectory();
		var config = new TimeSeriesConfig()
		{
			Interval = Duration.Parse("P1D"),
			Length = Duration.Parse("P31D")
		};
		using var a = new FileFlexibleTimeSeries(tempDir.FullName, "A", config);

		var ex = Assert.ThrowsException<CyclicSeriesDependencyException>(() => a.ConnectDownstream(a));
		CollectionAssert.AreEqual(new[] { a, a }, ex.Cycle.ToArray());
	}

	[TestMethod]
	public void RejectDependencyEdgeThatClosesALongerCycle()
	{
		using var tempDir = new TempDirectory();
		var config = new TimeSeriesConfig()
		{
			Interval = Duration.Parse("P1D"),
			Length = Duration.Parse("P31D")
		};
		using var a = new FileFlexibleTimeSeries(tempDir.FullName, "A", config);
		using var b = new FileFlexibleTimeSeries(tempDir.FullName, "B", config);
		using var c = new FileFlexibleTimeSeries(tempDir.FullName, "C", config);

		a.ConnectDownstream(b);
		b.ConnectDownstream(c);

		// C -> A closes A -> B -> C -> A
		var ex = Assert.ThrowsException<CyclicSeriesDependencyException>(() => c.ConnectDownstream(a));
		CollectionAssert.AreEqual(new[] { c, a, b, c }, ex.Cycle.ToArray());
	}

	[TestMethod]
	public void AllowDiamondDependencyWithoutCycle()
	{
		using var tempDir = new TempDirectory();
		var config = new TimeSeriesConfig()
		{
			Interval = Duration.Parse("P1D"),
			Length = Duration.Parse("P31D")
		};
		using var a = new FileFlexibleTimeSeries(tempDir.FullName, "A", config);
		using var b = new FileFlexibleTimeSeries(tempDir.FullName, "B", config);
		using var c = new FileFlexibleTimeSeries(tempDir.FullName, "C", config);
		using var d = new FileFlexibleTimeSeries(tempDir.FullName, "D", config);

		// A -> B, A -> C, B -> D, C -> D: two paths to D but no cycle
		a.ConnectDownstream(b);
		a.ConnectDownstream(c);
		b.ConnectDownstream(d);
		c.ConnectDownstream(d);

		// Closing D -> A would be a cycle, though
		Assert.ThrowsException<CyclicSeriesDependencyException>(() => d.ConnectDownstream(a));
	}

	[TestMethod]
	public void AllowDependencyEdgeAfterTheConflictingOneIsRemoved()
	{
		using var tempDir = new TempDirectory();
		var config = new TimeSeriesConfig()
		{
			Interval = Duration.Parse("P1D"),
			Length = Duration.Parse("P31D")
		};
		using var a = new FileFlexibleTimeSeries(tempDir.FullName, "A", config);
		using var b = new FileFlexibleTimeSeries(tempDir.FullName, "B", config);

		a.ConnectDownstream(b);
		Assert.ThrowsException<CyclicSeriesDependencyException>(() => b.ConnectDownstream(a));

		a.DisconnectDownstream(b);
		// The conflicting edge is gone, so the reverse edge is now acyclic
		b.ConnectDownstream(a);
	}

	[TestMethod]
	public void KeepDependencyEdgeUntilAllRegistrationsAreRemoved()
	{
		using var tempDir = new TempDirectory();
		var config = new TimeSeriesConfig()
		{
			Interval = Duration.Parse("P1D"),
			Length = Duration.Parse("P31D")
		};
		using var a = new FileFlexibleTimeSeries(tempDir.FullName, "A", config);
		using var b = new FileFlexibleTimeSeries(tempDir.FullName, "B", config);

		// Two processors form the same A -> B edge
		a.ConnectDownstream(b);
		a.ConnectDownstream(b);

		a.DisconnectDownstream(b);
		// One registration remains, so the edge still stands and B -> A is still a cycle
		Assert.ThrowsException<CyclicSeriesDependencyException>(() => b.ConnectDownstream(a));

		a.DisconnectDownstream(b);
		// Now the edge is gone
		b.ConnectDownstream(a);
	}
}
