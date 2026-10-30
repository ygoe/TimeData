using Unclassified.TimeData.Storage;
using Unclassified.TimeData.UnitTests.Helpers;

namespace Unclassified.TimeData.UnitTests.Storage;

/// <summary>
/// Behaviour tests that every <see cref="FlexibleTimeSeries"/> implementation must pass, as seen
/// through the <see cref="TimeSeries"/> members. Each implementation runs them in a derived test
/// class that creates its series.
/// </summary>
public abstract class FlexibleTimeSeriesShould
{
	/// <summary>
	/// Creates the series under test. The test disposes it.
	/// </summary>
	protected abstract FlexibleTimeSeries CreateSeries(string fileNamePrefix, TimeSeriesConfig config);

	/// <summary>
	/// Closes the open files of a file-based series, so that the following reads have to reopen
	/// them. Does nothing for a series without files.
	/// </summary>
	protected virtual void CloseFiles(FlexibleTimeSeries series)
	{
	}

	[TestMethod]
	public void RejectInvalidConfig()
	{
		// TODO: This is almost the same as in FixedTimeSeriesShould
		Assert.ThrowsException<ArgumentException>(() =>
		{
			using var series = CreateSeries("test", new()
			{
				StorageType = TimeSeriesStorageType.None,
				Interval = Duration.Parse("PT5M"),
				Length = Duration.Parse("PT1H")
			});
		});
		Assert.ThrowsException<ArgumentOutOfRangeException>(() =>
		{
			using var series = CreateSeries("test", new()
			{
				StorageType = TimeSeriesStorageType.Int16,
				StorageFactor = 0,
				Interval = Duration.Parse("PT5M"),
				Length = Duration.Parse("PT1H")
			});
		});
		Assert.ThrowsException<ArgumentOutOfRangeException>(() =>
		{
			using var series = CreateSeries("test", new()
			{
				StorageType = TimeSeriesStorageType.Int16,
				StorageFactor = -1,
				Interval = Duration.Parse("PT5M"),
				Length = Duration.Parse("PT1H")
			});
		});
		Assert.ThrowsException<ArgumentException>(() =>
		{
			using var series = CreateSeries("test", new()
			{
				StorageType = TimeSeriesStorageType.Int16,
				Interval = Duration.Parse("-PT5M"),
				Length = Duration.Parse("PT1H")
			});
		});
		Assert.ThrowsException<ArgumentException>(() =>
		{
			using var series = CreateSeries("test", new()
			{
				StorageType = TimeSeriesStorageType.Int16,
				Interval = Duration.Parse("PT5M"),
				Length = Duration.Parse("-PT1H")
			});
		});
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

		using var series = CreateSeries("", config);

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
	public void ReadZeroMinMaxValuesWithoutMinMaxConfig()
	{
		var config = new TimeSeriesConfig()
		{
			Interval = Duration.Parse("P1D"),
			Length = Duration.Parse("P31D"),
		};
		var time = new DateTime(2024, 1, 1, 6, 0, 0, DateTimeKind.Utc);

		using var series = CreateSeries("", config);

		series.AddOrUpdate(new TimeValue(time, 12, 10, 16));

		TestHelper.AssertRecordWithMinMax(new TimeValue(time, 12, 0, 0), series.Get(time));
	}

	[TestMethod]
	public void WriteAndReadWithFlags()
	{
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

		using var series = CreateSeries("", config);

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
	public void IgnoreIdenticalRecord()
	{
		var config = new TimeSeriesConfig()
		{
			Interval = Duration.Parse("P1D"),
			Length = Duration.Parse("P31D"),
			HasMinMaxValues = true
		};
		var record = new TimeValue(new DateTime(2024, 1, 1, 6, 0, 0, DateTimeKind.Utc), 12, 10, 16);

		using var series = CreateSeries("", config);

		var captured = new List<TimeValue>();
		series.RecordAdded += (sender, addedRecord) => captured.Add(addedRecord);

		series.AddOrUpdate(record);
		series.AddOrUpdate(record);

		Assert.AreEqual(1, captured.Count);
		TestHelper.AssertRecordWithMinMax(record, series.Get(record.Time));
	}

	[TestMethod]
	public void WriteAndReadRangeWithOverwrite()
	{
		TimeValue[] records = [
			new TimeValue(new DateTime(2024, 1, 1, 6, 0, 0, DateTimeKind.Utc), 11),
			new TimeValue(new DateTime(2024, 1, 1, 6, 5, 0, DateTimeKind.Utc), 22),
			new TimeValue(new DateTime(2024, 1, 2, 6, 10, 0, DateTimeKind.Utc), 33),
			new TimeValue(new DateTime(2024, 1, 1, 6, 5, 0, DateTimeKind.Utc), 44),
			new TimeValue(new DateTime(2024, 1, 2, 6, 10, 0, DateTimeKind.Utc), 0, TimeValueFlags.EmptyRecord),
			new TimeValue(new DateTime(2024, 1, 2, 6, 40, 0, DateTimeKind.Utc), 66),
		];

		using var series = CreateSeries(
			"",
			new()
			{
				StorageType = TimeSeriesStorageType.Int16,
				Interval = Duration.Parse("PT5H"),
				Length = Duration.Parse("P2D")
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
	public void WriteAndReadRange()
	{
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

		using var series = CreateSeries("", config);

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
	public void WriteAndReadLatest()
	{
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

		using var series = CreateSeries("", config);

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

		using var series = CreateSeries("", config);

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
		CloseFiles(series);

		readRecords = series.GetFirst(DateTime.MinValue, 100).ToArray();

		Assert.AreEqual(records.Length, readRecords.Length);
		TestHelper.AssertRecords(records, readRecords);

		readRecords = series.GetFirst(DateTime.MinValue, 0).ToArray();

		Assert.AreEqual(0, readRecords.Length);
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
		var timeZone = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
		var config = new TimeSeriesConfig()
		{
			StorageType = TimeSeriesStorageType.Float64,
			Interval = Duration.Parse(interval),
			Length = Duration.Parse(length),
			TimeZone = timeZone
		};
		var time = new DateTime(2024, 1, 10, 7, 0, 0, kind);

		using var series = CreateSeries("test.", config);

		series.AddOrUpdate(new TimeValue(time, 123.45));

		var recordUtc = new TimeValue(time, 123.45).ToUniversalTime(timeZone);
		var readRecord = series.Get(time);
		TestHelper.AssertRecord(recordUtc, readRecord);
		Assert.AreEqual(DateTimeKind.Utc, readRecord.Time.Kind);
	}

	[TestMethod]
	public void ChangeLength()
	{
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

		using var series = CreateSeries("", config);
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
	public void EmitButNotStoreWithDoNotPersist()
	{
		var config = new TimeSeriesConfig()
		{
			Interval = Duration.Parse("P1D"),
			Length = Duration.Parse("P31D")
		};
		using var series = CreateSeries("", config);

		var captured = new List<TimeValue>();
		series.RecordAdded += (sender, record) => captured.Add(record);

		var record = new TimeValue(new DateTime(2024, 1, 1, 6, 0, 0, DateTimeKind.Utc), 42);
		series.AddOrUpdate(record, ProcessingFlags.DoNotPersist);

		// The event was raised
		Assert.AreEqual(1, captured.Count);
		TestHelper.AssertRecord(record, captured[0]);

		// But nothing was written
		TestHelper.AssertRecord(TimeValue.Empty, series.Get(record.Time));
	}

	[TestMethod]
	public void EmitAndRevokeRunningValueWithoutPersisting()
	{
		var config = new TimeSeriesConfig()
		{
			Interval = Duration.Parse("P1D"),
			Length = Duration.Parse("P31D")
		};
		using var series = CreateSeries("", config);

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
	}

	[TestMethod]
	public void BufferDoNotPersistRecord()
	{
		var config = new TimeSeriesConfig()
		{
			Interval = Duration.Parse("P1D"),
			Length = Duration.Parse("P31D")
		};
		using var series = CreateSeries("", config);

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
		var config = new TimeSeriesConfig()
		{
			Interval = Duration.Parse("P1D"),
			Length = Duration.Parse("P31D")
		};
		using var series = CreateSeries("", config);

		Assert.ThrowsException<InvalidOperationException>(() => series.AddOrUpdate(
			new TimeValue(new DateTime(2024, 1, 1, 6, 0, 0, DateTimeKind.Utc), double.NaN),
			ProcessingFlags.DoNotPersist));
	}

	[TestMethod]
	public void DeduplicateBufferedRecordsByTime()
	{
		var config = new TimeSeriesConfig()
		{
			Interval = Duration.Parse("P1D"),
			Length = Duration.Parse("P31D")
		};
		using var series = CreateSeries("", config);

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
		var config = new TimeSeriesConfig()
		{
			Interval = Duration.Parse("P1D"),
			Length = Duration.Parse("P31D")
		};
		using var series = CreateSeries("self", config);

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
		var config = new TimeSeriesConfig()
		{
			Interval = Duration.Parse("P1D"),
			Length = Duration.Parse("P31D")
		};
		using var seriesA = CreateSeries("A", config);
		using var seriesB = CreateSeries("B", config);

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
		var config = new TimeSeriesConfig()
		{
			Interval = Duration.Parse("P1D"),
			Length = Duration.Parse("P31D")
		};
		using var seriesA = CreateSeries("A", config);
		using var seriesB = CreateSeries("B", config);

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
		var config = new TimeSeriesConfig()
		{
			Interval = Duration.Parse("P1D"),
			Length = Duration.Parse("P31D")
		};
		using var source = CreateSeries("S", config);
		using var downstream = CreateSeries("D", config);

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
		var config = new TimeSeriesConfig()
		{
			Interval = Duration.Parse("P1D"),
			Length = Duration.Parse("P31D")
		};
		using var series = CreateSeries("", config);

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
					// DoNotPersist keeps the storage lock out of the way so the contention lands on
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
		var config = new TimeSeriesConfig()
		{
			Interval = Duration.Parse("P1D"),
			Length = Duration.Parse("P31D")
		};
		using var a = CreateSeries("A", config);

		var ex = Assert.ThrowsException<CyclicSeriesDependencyException>(() => a.ConnectDownstream(a));
		CollectionAssert.AreEqual(new[] { a, a }, ex.Cycle.ToArray());
	}

	[TestMethod]
	public void RejectDependencyEdgeThatClosesALongerCycle()
	{
		var config = new TimeSeriesConfig()
		{
			Interval = Duration.Parse("P1D"),
			Length = Duration.Parse("P31D")
		};
		using var a = CreateSeries("A", config);
		using var b = CreateSeries("B", config);
		using var c = CreateSeries("C", config);

		a.ConnectDownstream(b);
		b.ConnectDownstream(c);

		// C -> A closes A -> B -> C -> A
		var ex = Assert.ThrowsException<CyclicSeriesDependencyException>(() => c.ConnectDownstream(a));
		CollectionAssert.AreEqual(new[] { c, a, b, c }, ex.Cycle.ToArray());
	}

	[TestMethod]
	public void AllowDiamondDependencyWithoutCycle()
	{
		var config = new TimeSeriesConfig()
		{
			Interval = Duration.Parse("P1D"),
			Length = Duration.Parse("P31D")
		};
		using var a = CreateSeries("A", config);
		using var b = CreateSeries("B", config);
		using var c = CreateSeries("C", config);
		using var d = CreateSeries("D", config);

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
		var config = new TimeSeriesConfig()
		{
			Interval = Duration.Parse("P1D"),
			Length = Duration.Parse("P31D")
		};
		using var a = CreateSeries("A", config);
		using var b = CreateSeries("B", config);

		a.ConnectDownstream(b);
		Assert.ThrowsException<CyclicSeriesDependencyException>(() => b.ConnectDownstream(a));

		a.DisconnectDownstream(b);
		// The conflicting edge is gone, so the reverse edge is now acyclic
		b.ConnectDownstream(a);
	}

	[TestMethod]
	public void KeepDependencyEdgeUntilAllRegistrationsAreRemoved()
	{
		var config = new TimeSeriesConfig()
		{
			Interval = Duration.Parse("P1D"),
			Length = Duration.Parse("P31D")
		};
		using var a = CreateSeries("A", config);
		using var b = CreateSeries("B", config);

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
