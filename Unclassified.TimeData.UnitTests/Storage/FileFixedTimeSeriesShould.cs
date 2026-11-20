using Unclassified.TimeData.Storage;
using Unclassified.TimeData.UnitTests.Helpers;

namespace Unclassified.TimeData.UnitTests.Storage;

[TestClass]
public class FileFixedTimeSeriesShould
{
	//[TestMethod]
	public void Create()
	{
		using var tempDir = new TempDirectory();
		var config = new TimeSeriesConfig()
		{
			StorageType = TimeSeriesStorageType.Float64,
			Interval = Duration.Parse("PT15M"),
			Length = Duration.Parse("P1D"),
			HasMinMaxValues = false
		};

		using (var series = new FileFixedTimeSeries(tempDir.FullName, "test", config))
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
		var config = new TimeSeriesConfig()
		{
			StorageType = TimeSeriesStorageType.Float64,
			Interval = Duration.Parse("PT15M"),
			Length = Duration.Parse("P1D"),
			HasMinMaxValues = false
		};
		string fileName = Path.Combine(tempDir.FullName, "test.db");
		// TODO: Write from test sample
		File.WriteAllBytes(fileName, []);

		using var series = new FileFixedTimeSeries(tempDir.FullName, "test", config);

		Assert.AreEqual(Duration.Parse("PT5M"), series.Config.Interval);
		Assert.AreEqual(Duration.Parse("P2D"), series.Config.Length);
		Assert.IsFalse(series.Config.HasMinMaxValues);
	}

	[TestMethod]
	public void RejectInvalidConfig()
	{
		using var tempDir = new TempDirectory();
		Assert.ThrowsException<ArgumentException>(() =>
		{
			using var series = new FileFixedTimeSeries(tempDir.FullName, "test", new()
			{
				StorageType = TimeSeriesStorageType.None,
				Interval = Duration.Parse("PT5M"),
				Length = Duration.Parse("PT1H")
			});
		});
		Assert.ThrowsException<ArgumentOutOfRangeException>(() =>
		{
			using var series = new FileFixedTimeSeries(tempDir.FullName, "test", new()
			{
				StorageType = TimeSeriesStorageType.Int16,
				StorageFactor = 0,
				Interval = Duration.Parse("PT5M"),
				Length = Duration.Parse("PT1H")
			});
		});
		Assert.ThrowsException<ArgumentOutOfRangeException>(() =>
		{
			using var series = new FileFixedTimeSeries(tempDir.FullName, "test", new()
			{
				StorageType = TimeSeriesStorageType.Int16,
				StorageFactor = -1,
				Interval = Duration.Parse("PT5M"),
				Length = Duration.Parse("PT1H")
			});
		});
		Assert.ThrowsException<ArgumentException>(() =>
		{
			using var series = new FileFixedTimeSeries(tempDir.FullName, "test", new()
			{
				StorageType = TimeSeriesStorageType.Int16,
				Interval = Duration.Parse("-PT5M"),
				Length = Duration.Parse("PT1H")
			});
		});
		Assert.ThrowsException<ArgumentException>(() =>
		{
			using var series = new FileFixedTimeSeries(tempDir.FullName, "test", new()
			{
				StorageType = TimeSeriesStorageType.Int16,
				Interval = Duration.Parse("PT5M"),
				Length = Duration.Parse("-PT1H")
			});
		});
		Assert.ThrowsException<ArgumentException>(() =>
		{
			using var series = new FileFixedTimeSeries(tempDir.FullName, "test", new()
			{
				StorageType = TimeSeriesStorageType.Int16,
				Interval = Duration.Parse("P1D"),
				Length = Duration.Parse("P1M")
			});
		});
		Assert.ThrowsException<ArgumentException>(() =>
		{
			using var series = new FileFixedTimeSeries(tempDir.FullName, "test", new()
			{
				StorageType = TimeSeriesStorageType.Int16,
				Interval = Duration.Parse("P2D"),
				Length = Duration.Parse("P1D")
			});
		});
	}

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

	[TestMethod]
	public void WriteAndReadMonthInterval()
	{
		using var tempDir = new TempDirectory();
		var config = new TimeSeriesConfig()
		{
			Interval = Duration.Parse("P1M"),
			Length = Duration.Parse("P1Y")
		};
		TimeValue[] records = [
			new TimeValue(new DateTime(2024, 1, 1), 12.3),
			new TimeValue(new DateTime(2024, 2, 1), 3000),
			new TimeValue(new DateTime(2024, 3, 1), 0.01),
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

			TestHelper.AssertRecord(records[0].ToUniversalTime(config.TimeZone), series.Get(records[0].Time));
			TestHelper.AssertRecord(records[1].ToUniversalTime(config.TimeZone), series.Get(records[1].Time));
			TestHelper.AssertRecord(records[2].ToUniversalTime(config.TimeZone), series.Get(records[2].Time));
		}
	}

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

		Assert.AreEqual(3, readRecords.Length);
		TestHelper.AssertRecords([
			records[0],
			records[3],
			records[5]
		], readRecords);
	}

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

		Assert.AreEqual(0, readRecords.Length);

		series.AddOrUpdate(records[0]);

		readRecords = series.GetRange(
			new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc),
			new DateTime(2024, 1, 1, 23, 0, 0, DateTimeKind.Utc)).ToArray();

		Assert.AreEqual(1, readRecords.Length);
		TestHelper.AssertRecord(records[0], readRecords[0]);

		series.AddOrUpdate(records[1]);

		readRecords = series.GetRange(
			new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc),
			new DateTime(2024, 1, 1, 23, 0, 0, DateTimeKind.Utc)).ToArray();

		Assert.AreEqual(2, readRecords.Length);
		TestHelper.AssertRecord(records[0], readRecords[1]);
		TestHelper.AssertRecord(records[1], readRecords[0]);
	}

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

		Assert.AreEqual(records.Length - 1, readRecords.Length);
		TestHelper.AssertRecords([.. records[1..].OrderBy(r => r.Time)], readRecords);
	}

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

		Assert.AreEqual(1, readRecords.Length);
		TestHelper.AssertRecords([records[0]], readRecords);

		readRecords = series.GetLatest(new DateTime(2024, 1, 1, 6, 2, 30, DateTimeKind.Utc), 1).ToArray();

		Assert.AreEqual(1, readRecords.Length);
		TestHelper.AssertRecords([records[0]], readRecords);

		readRecords = series.GetLatest(new DateTime(2024, 1, 1, 6, 5, 0, DateTimeKind.Utc), 1).ToArray();

		Assert.AreEqual(1, readRecords.Length);
		TestHelper.AssertRecords([records[1]], readRecords);

		readRecords = series.GetLatest(new DateTime(2024, 1, 2, 0, 0, 0, DateTimeKind.Utc), 2).ToArray();

		Assert.AreEqual(2, readRecords.Length);
		TestHelper.AssertRecords([records[4], records[5]], readRecords);

		readRecords = series.GetLatest(new DateTime(2024, 1, 1, 3, 0, 0, DateTimeKind.Utc), 1).ToArray();

		Assert.AreEqual(0, readRecords.Length);

		readRecords = series.GetLatest(DateTime.MinValue, 1).ToArray();

		Assert.AreEqual(0, readRecords.Length);

		readRecords = series.GetLatest(DateTime.MaxValue, 1).ToArray();

		Assert.AreEqual(1, readRecords.Length);
		TestHelper.AssertRecords([records[5]], readRecords);

		readRecords = series.GetLatest(DateTime.MaxValue, 0).ToArray();

		Assert.AreEqual(0, readRecords.Length);
	}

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

		Assert.AreEqual(0, readRecords.Length);

		readRecords = series.GetLatest(DateTime.MaxValue, 1).ToArray();

		Assert.AreEqual(0, readRecords.Length);
	}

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

		Assert.AreEqual(1, readRecords.Length);
		TestHelper.AssertRecords([records[0]], readRecords);

		readRecords = series.GetFirst(new DateTime(2024, 1, 1, 6, 0, 0, DateTimeKind.Utc), 1).ToArray();

		Assert.AreEqual(1, readRecords.Length);
		TestHelper.AssertRecords([records[0]], readRecords);

		readRecords = series.GetFirst(new DateTime(2024, 1, 1, 6, 2, 30, DateTimeKind.Utc), 3).ToArray();

		Assert.AreEqual(3, readRecords.Length);
		TestHelper.AssertRecords([records[1], records[2], records[3]], readRecords);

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

		using var series = new FileFixedTimeSeries(tempDir.FullName, "test", config);

		var readRecords = series.GetFirst(DateTime.MinValue, 1).ToArray();

		Assert.AreEqual(0, readRecords.Length);

		readRecords = series.GetFirst(DateTime.MaxValue, 1).ToArray();

		Assert.AreEqual(0, readRecords.Length);
	}

	[TestMethod]
	public void NotWriteUnalignedTimes()
	{
		using var tempDir = new TempDirectory();
		var config = new TimeSeriesConfig()
		{
			StorageType = TimeSeriesStorageType.Int8,
			Interval = Duration.Parse("PT15M"),
			Length = Duration.Parse("P1D")
		};
		using var series = new FileFixedTimeSeries(tempDir.FullName, "test", config);

		Assert.ThrowsException<ArgumentException>(() => series.AddOrUpdate(
			new TimeValue(new DateTime(2024, 1, 1, 6, 0, 2, DateTimeKind.Utc), 12)));
		Assert.ThrowsException<ArgumentException>(() => series.AddOrUpdate(
			new TimeValue(new DateTime(2024, 1, 1, 6, 1, 0, DateTimeKind.Utc), 12)));
		Assert.ThrowsException<ArgumentException>(() => series.AddOrUpdate(
			new TimeValue(new DateTime(2024, 1, 1, 6, 5, 0, DateTimeKind.Utc), 12)));
	}

	[TestMethod]
	public void NotUseDisposed()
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
		Assert.ThrowsException<ObjectDisposedException>(() => series.AddOrUpdate(
			new TimeValue(new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc), 12)));
		Assert.ThrowsException<ObjectDisposedException>(() => series.Get(
			new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc)));
		Assert.ThrowsException<ObjectDisposedException>(() => series.GetRange(
			new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc),
			new DateTime(2024, 1, 2, 0, 0, 0, DateTimeKind.Utc)).ToList());
	}

	[TestMethod]
	[DataRow(TimeSeriesStorageType.Int16, 0.1, 22, 20)]
	[DataRow(TimeSeriesStorageType.Int16, 10, 5.123456, 5.1)]
	[DataRow(TimeSeriesStorageType.Int16, 100, 5.123456, 5.12)]
	[DataRow(TimeSeriesStorageType.Int16, 1000, 5.123456, 5.123)]
	[DataRow(TimeSeriesStorageType.Int32, 10000, 5.123456, 5.1235)]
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

	[TestMethod]
	// Time zone with DST offset 1h
	[DataRow("PT5M", "P1D", "Europe/Berlin", 7, DateTimeKind.Local)]
	[DataRow("PT5M", "P1D", "Europe/Berlin", 7, DateTimeKind.Unspecified)]
	[DataRow("PT5M", "P1D", "Europe/Berlin", 7, DateTimeKind.Utc)]
	[DataRow("PT1H", "P1D", "Europe/Berlin", 7, DateTimeKind.Local)]
	[DataRow("PT1H", "P1D", "Europe/Berlin", 7, DateTimeKind.Unspecified)]
	[DataRow("PT1H", "P1D", "Europe/Berlin", 7, DateTimeKind.Utc)]
	[DataRow("PT3H", "P1D", "Europe/Berlin", 6, DateTimeKind.Local)]
	[DataRow("PT3H", "P1D", "Europe/Berlin", 6, DateTimeKind.Unspecified)]
	[DataRow("PT3H", "P1D", "Europe/Berlin", 5, DateTimeKind.Utc)]
	[DataRow("P1D", "P10D", "Europe/Berlin", 0, DateTimeKind.Local)]
	[DataRow("P1D", "P10D", "Europe/Berlin", 0, DateTimeKind.Unspecified)]
	[DataRow("P1D", "P10D", "Europe/Berlin", 23, DateTimeKind.Utc)]
	// Time zone without DST
	[DataRow("P1D", "P10D", "Asia/Singapore", 0, DateTimeKind.Local)]
	[DataRow("P1D", "P10D", "Asia/Singapore", 0, DateTimeKind.Unspecified)]
	[DataRow("P1D", "P10D", "Asia/Singapore", 16, DateTimeKind.Utc)]
	// No local time zone
	[DataRow("P1D", "P10D", "Etc/UTC", 0, DateTimeKind.Local)]
	[DataRow("P1D", "P10D", "Etc/UTC", 0, DateTimeKind.Unspecified)]
	[DataRow("P1D", "P10D", "Etc/UTC", 0, DateTimeKind.Utc)]
	public void WriteAndReadWithTimeZone(
		string interval,
		string length,
		string timeZoneId,
		int hour,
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
		var time = new DateTime(2024, 1, 10, hour, 0, 0, kind);

		using var series = new FileFixedTimeSeries(tempDir.FullName, "test", config);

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
		Assert.AreEqual(records.Length, readRecords.Length);
		TestHelper.AssertRecords(records, readRecords);
	}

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
			Assert.AreEqual(records.Length, readRecords.Length);
			TestHelper.AssertRecords(records, readRecords);
		}
	}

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

	[TestMethod]
	public void ReleaseFileWhenRejectingDifferentInterval()
	{
		using var tempDir = new TempDirectory();
		var config = new TimeSeriesConfig()
		{
			Interval = Duration.Parse("PT5M"),
			Length = Duration.Parse("PT1H")
		};
		var series = new FileFixedTimeSeries(tempDir.FullName, "test", config);
		series.Dispose();
		var otherConfig = new TimeSeriesConfig(config) { Interval = Duration.Parse("PT15M") };

		Assert.ThrowsException<InvalidOperationException>(() =>
			new FileFixedTimeSeries(tempDir.FullName, "test", otherConfig, allowRecreate: true));

		File.Delete(series.fileName);
	}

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
		Assert.AreEqual(records.Length, readRecords.Length);
		TestHelper.AssertRecords(records, readRecords);
		series.Dispose();
		Assert.AreEqual(81, new FileInfo(series.fileName).Length);

		var file = File.Open(series.fileName, FileMode.Open, FileAccess.ReadWrite);
		file.SetLength(file.Length - 1);
		file.Close();
		Assert.AreEqual(80, new FileInfo(series.fileName).Length);

		series = new FileFixedTimeSeries(tempDir.FullName, "test", config);
		readRecords = series.GetRange(DateTime.MinValue, DateTime.MaxValue).ToArray();
		Assert.AreEqual(records.Length - 1, readRecords.Length);
		TestHelper.AssertRecords(records[..^1], readRecords);
		series.Dispose();
		Assert.AreEqual(78, new FileInfo(series.fileName).Length);

		series = new FileFixedTimeSeries(tempDir.FullName, "test", config);
		readRecords = series.GetRange(DateTime.MinValue, DateTime.MaxValue).ToArray();
		Assert.AreEqual(records.Length - 1, readRecords.Length);
		TestHelper.AssertRecords(records[..^1], readRecords);
		series.Dispose();
	}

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
		Assert.AreEqual(1, captured.Count);
		TestHelper.AssertRecord(new TimeValue(time, 42), captured[0]);

		// But nothing was stored and the window did not advance
		Assert.IsTrue(series.Get(time).IsEmpty);
		Assert.AreEqual(DateTime.MinValue, series.EndTime);
	}

	[TestMethod]
	public void StillValidateDoNotPersistRecord()
	{
		using var tempDir = new TempDirectory();
		var config = new TimeSeriesConfig()
		{
			StorageType = TimeSeriesStorageType.Int16,
			Interval = Duration.Parse("PT15M"),
			Length = Duration.Parse("P1D")
		};
		using var series = new FileFixedTimeSeries(tempDir.FullName, "test", config);

		// An unaligned time is rejected even when not persisting
		Assert.ThrowsException<ArgumentException>(() => series.AddOrUpdate(
			new TimeValue(new DateTime(2024, 1, 1, 6, 5, 0, DateTimeKind.Utc), 12),
			ProcessingFlags.DoNotPersist));
	}
}
