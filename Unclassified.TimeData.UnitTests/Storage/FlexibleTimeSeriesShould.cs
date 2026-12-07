using System.Globalization;
using Unclassified.TimeData.Storage;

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

	/// <summary>
	/// Checks that a series without min/max values reads them back as zero.
	/// </summary>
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

	/// <summary>
	/// Checks that records are read back with their ratings and quality flags.
	/// </summary>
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

	/// <summary>
	/// Checks that adding a record identical to the stored one raises no second RecordAdded event.
	/// </summary>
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

		Assert.HasCount(1, captured);
		TestHelper.AssertRecordWithMinMax(record, series.Get(record.Time));
	}

	/// <summary>
	/// Checks that GetRange returns the latest value of a replaced record and leaves out a deleted
	/// one.
	/// </summary>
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

		Assert.HasCount(3, readRecords);
		TestHelper.AssertRecords([
			records[0],
			records[3],
			records[5]
		], readRecords);
	}

	/// <summary>
	/// Checks that GetRange returns the records within the given times, both included, for the
	/// whole series, its start, its end and its middle.
	/// </summary>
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
	/// Checks that GetLatest returns up to the given number of records at or before a time, in
	/// ascending order.
	/// </summary>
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

		Assert.HasCount(1, readRecords);
		TestHelper.AssertRecords([records[0]], readRecords);

		readRecords = series.GetLatest(new DateTime(2024, 1, 1, 6, 2, 30, DateTimeKind.Utc), 1).ToArray();

		Assert.HasCount(1, readRecords);
		TestHelper.AssertRecords([records[0]], readRecords);

		readRecords = series.GetLatest(new DateTime(2024, 1, 1, 6, 5, 0, DateTimeKind.Utc), 1).ToArray();

		Assert.HasCount(1, readRecords);
		TestHelper.AssertRecords([records[1]], readRecords);

		readRecords = series.GetLatest(new DateTime(2024, 1, 1, 20, 31, 0, DateTimeKind.Utc), 10).ToArray();

		Assert.HasCount(5, readRecords);
		TestHelper.AssertRecords([records[0], records[1], records[2], records[3], records[4]], readRecords);

		readRecords = series.GetLatest(new DateTime(2024, 1, 2, 0, 0, 0, DateTimeKind.Utc), 2).ToArray();

		Assert.HasCount(2, readRecords);
		TestHelper.AssertRecords([records[4], records[5]], readRecords);

		readRecords = series.GetLatest(new DateTime(2024, 1, 1, 3, 0, 0, DateTimeKind.Utc), 1).ToArray();

		Assert.IsEmpty(readRecords);

		readRecords = series.GetLatest(DateTime.MinValue, 1).ToArray();

		Assert.IsEmpty(readRecords);

		readRecords = series.GetLatest(DateTime.MaxValue, 1).ToArray();

		Assert.HasCount(1, readRecords);
		TestHelper.AssertRecords([records[^1]], readRecords);

		readRecords = series.GetLatest(DateTime.MaxValue, 100).ToArray();

		Assert.HasCount(records.Length, readRecords);
		TestHelper.AssertRecords(records, readRecords);

		readRecords = series.GetLatest(DateTime.MaxValue, 0).ToArray();

		Assert.IsEmpty(readRecords);
	}

	/// <summary>
	/// Checks that GetFirst returns up to the given number of records at or after a time, in
	/// ascending order, also after the files were closed.
	/// </summary>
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

		Assert.HasCount(1, readRecords);
		TestHelper.AssertRecords([records[0]], readRecords);

		readRecords = series.GetFirst(new DateTime(2024, 1, 1, 6, 0, 0, DateTimeKind.Utc), 1).ToArray();

		Assert.HasCount(1, readRecords);
		TestHelper.AssertRecords([records[0]], readRecords);

		readRecords = series.GetFirst(new DateTime(2024, 1, 1, 6, 2, 30, DateTimeKind.Utc), 4).ToArray();

		Assert.HasCount(4, readRecords);
		TestHelper.AssertRecords([records[1], records[2], records[3], records[4]], readRecords);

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

		// Also require to reopen existing files
		CloseFiles(series);

		readRecords = series.GetFirst(DateTime.MinValue, 100).ToArray();

		Assert.HasCount(records.Length, readRecords);
		TestHelper.AssertRecords(records, readRecords);

		readRecords = series.GetFirst(DateTime.MinValue, 0).ToArray();

		Assert.IsEmpty(readRecords);
	}

	/// <summary>
	/// Checks that a record added in local, unspecified or UTC time is stored and read back at the
	/// matching UTC time in the series' time zone.
	/// </summary>
	[TestMethod]
	// Standard and daylight saving time
	[DataRow("Europe/Berlin", "2024-01-10T07:00", DateTimeKind.Unspecified, "2024-01-10T06:00")]
	[DataRow("Europe/Berlin", "2024-07-10T07:00", DateTimeKind.Unspecified, "2024-07-10T05:00")]
	// Before and after both changes
	[DataRow("Europe/Berlin", "2024-03-31T01:30", DateTimeKind.Unspecified, "2024-03-31T00:30")]
	[DataRow("Europe/Berlin", "2024-03-31T03:30", DateTimeKind.Unspecified, "2024-03-31T01:30")]
	[DataRow("Europe/Berlin", "2024-10-27T01:30", DateTimeKind.Unspecified, "2024-10-26T23:30")]
	[DataRow("Europe/Berlin", "2024-10-27T03:30", DateTimeKind.Unspecified, "2024-10-27T02:30")]
	// A local time is read in the series' time zone, not the machine's
	[DataRow("Europe/Berlin", "2024-01-10T07:00", DateTimeKind.Local, "2024-01-10T06:00")]
	[DataRow("Europe/Berlin", "2024-01-10T07:00", DateTimeKind.Utc, "2024-01-10T07:00")]
	// Without daylight saving time, across the date line of UTC
	[DataRow("Asia/Singapore", "2024-01-10T07:00", DateTimeKind.Unspecified, "2024-01-09T23:00")]
	[DataRow("Etc/UTC", "2024-01-10T07:00", DateTimeKind.Unspecified, "2024-01-10T07:00")]
	public void WriteAndReadWithTimeZone(string timeZoneId, string time, DateTimeKind kind, string expectedUtc)
	{
		var config = new TimeSeriesConfig()
		{
			StorageType = TimeSeriesStorageType.Float64,
			Interval = Duration.Parse("P1D"),
			Length = Duration.Parse("P10D"),
			TimeZone = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId)
		};
		var recordTime = DateTime.SpecifyKind(DateTime.Parse(time, CultureInfo.InvariantCulture), kind);
		var expectedTime = DateTime.SpecifyKind(
			DateTime.Parse(expectedUtc, CultureInfo.InvariantCulture),
			DateTimeKind.Utc);
		using var series = CreateSeries("test.", config);

		series.AddOrUpdate(new TimeValue(recordTime, 123.45));

		var readRecord = series.Get(recordTime);
		TestHelper.AssertRecord(new TimeValue(expectedTime, 123.45), readRecord);
		Assert.AreEqual(DateTimeKind.Utc, readRecord.Time.Kind);
		TestHelper.AssertRecords([readRecord], series.GetRange(expectedTime, expectedTime).ToArray());
	}

	/// <summary>
	/// Checks that an empty record at a local time deletes the record at the matching UTC time.
	/// </summary>
	[TestMethod]
	public void DeleteRecordByLocalTime()
	{
		var config = new TimeSeriesConfig()
		{
			StorageType = TimeSeriesStorageType.Float64,
			Interval = Duration.Parse("P1D"),
			Length = Duration.Parse("P10D"),
			TimeZone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin")
		};
		var record1 = new TimeValue(new DateTime(2024, 1, 10, 6, 0, 0, DateTimeKind.Utc), 11);
		var record2 = new TimeValue(new DateTime(2024, 1, 10, 8, 0, 0, DateTimeKind.Utc), 22);
		using var series = CreateSeries("", config);
		series.AddOrUpdate(record1);
		series.AddOrUpdate(record2);

		// 07:00 in Berlin (UTC+1 in January) is record1
		var localTime = new DateTime(2024, 1, 10, 7, 0, 0, DateTimeKind.Unspecified);
		series.AddOrUpdate(TimeValue.EmptyFor(localTime));

		var readRecords = series.GetRange(DateTime.MinValue, DateTime.MaxValue).ToArray();
		TestHelper.AssertRecords([record2], readRecords);
	}

	/// <summary>
	/// Checks that a longer length is applied and keeps all records.
	/// </summary>
	[TestMethod]
	public void KeepRecordsWhenLengthGrows()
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
		Assert.HasCount(records.Length, readRecords);
		TestHelper.AssertRecords(records, readRecords);
	}

	/// <summary>
	/// Checks that a DoNotPersist record raises RecordAdded but is not stored.
	/// </summary>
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
		Assert.HasCount(1, captured);
		TestHelper.AssertRecord(record, captured[0]);

		// But nothing was written
		TestHelper.AssertRecord(TimeValue.Empty, series.Get(record.Time));
	}

	/// <summary>
	/// Checks that a DoNotPersist value and its revoking empty record both raise RecordAdded and
	/// neither is stored.
	/// </summary>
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
		Assert.HasCount(2, captured);
		Assert.IsTrue(captured[0].IsProvisional);
		Assert.IsTrue(captured[1].IsEmpty);

		// Neither was persisted
		TestHelper.AssertRecord(TimeValue.Empty, series.Get(time));
	}

	/// <summary>
	/// Checks that a buffered DoNotPersist record is delivered with the other buffered records in
	/// one batch but not stored.
	/// </summary>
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
		Assert.IsEmpty(captured);

		series.BufferRecordAddedEvent = false;

		// Both records were delivered, wrapped in one buffer bracket
		Assert.HasCount(2, captured);
		Assert.AreEqual(1, bufferStartCount);
		Assert.AreEqual(1, bufferEndCount);

		// Only the normal record was persisted
		TestHelper.AssertRecord(new TimeValue(persistedTime, 10), series.Get(persistedTime));
		TestHelper.AssertRecord(TimeValue.Empty, series.Get(transientTime));
	}

	/// <summary>
	/// Checks that a buffered batch delivers one event per time with its last value, in the order
	/// the times first appeared in that batch.
	/// </summary>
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
		Assert.HasCount(3, captured);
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

		Assert.HasCount(2, captured);
		TestHelper.AssertRecord(new TimeValue(time3, 32), captured[0]);
		TestHelper.AssertRecord(new TimeValue(time1, 13), captured[1]);
	}

	/// <summary>
	/// Checks that two handlers of one event writing the same downstream series one after the other
	/// are not taken for a cycle.
	/// </summary>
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

	/// <summary>
	/// Checks that records buffered from several threads at once are all delivered once each.
	/// </summary>
	[TestMethod]
	public async Task BufferRecordsAddedFromConcurrentThreads()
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
		await Task.WhenAll(tasks);
		series.BufferRecordAddedEvent = false;

		Assert.HasCount(threadCount * recordsPerThread, captured);
		Assert.HasCount(threadCount * recordsPerThread, captured.Select(r => r.Time).Distinct());
	}

	/// <summary>
	/// Checks that a deleted record before the latest one is left out of every read, also after the
	/// files were closed.
	/// </summary>
	[TestMethod]
	public void DeleteRecordBeforeLatest()
	{
		var config = new TimeSeriesConfig()
		{
			StorageType = TimeSeriesStorageType.Int16,
			Interval = Duration.Parse("P1D"),
			Length = Duration.Parse("P31D")
		};
		var record1 = new TimeValue(new DateTime(2024, 1, 1, 6, 0, 0, DateTimeKind.Utc), 11);
		var deletedTime = new DateTime(2024, 1, 1, 6, 15, 0, DateTimeKind.Utc);
		var record3 = new TimeValue(new DateTime(2024, 1, 1, 6, 30, 0, DateTimeKind.Utc), 33);
		using var series = CreateSeries("", config);
		series.AddOrUpdate(record1);
		series.AddOrUpdate(new TimeValue(deletedTime, 22));
		series.AddOrUpdate(record3);

		series.AddOrUpdate(TimeValue.EmptyFor(deletedTime));

		AssertRecordDeleted();
		// Also from reopened files
		CloseFiles(series);
		AssertRecordDeleted();

		void AssertRecordDeleted()
		{
			Assert.IsTrue(series.Get(deletedTime).IsEmpty);
			TestHelper.AssertRecords(
				[record1, record3],
				series.GetRange(DateTime.MinValue, DateTime.MaxValue).ToArray());
			TestHelper.AssertRecords([record1], series.GetLatest(deletedTime, 1).ToArray());
			TestHelper.AssertRecords(
				[record1, record3],
				series.GetLatest(DateTime.MaxValue, 2).ToArray());
			TestHelper.AssertRecords([record3], series.GetFirst(deletedTime, 1).ToArray());
		}
	}

	/// <summary>
	/// Checks that a record in the same millisecond as a stored one replaces it.
	/// </summary>
	[TestMethod]
	public void ReplaceRecordInSameMillisecond()
	{
		var config = new TimeSeriesConfig()
		{
			Interval = Duration.Parse("P1D"),
			Length = Duration.Parse("P31D")
		};
		var time = new DateTime(2024, 1, 1, 6, 0, 0, DateTimeKind.Utc);
		using var series = CreateSeries("", config);
		series.AddOrUpdate(new TimeValue(time.AddTicks(1), 11));

		series.AddOrUpdate(new TimeValue(time.AddTicks(9_000), 22));

		// Both times are truncated to the same millisecond
		TestHelper.AssertRecords(
			[new TimeValue(time, 22)],
			series.GetRange(DateTime.MinValue, DateTime.MaxValue).ToArray());
	}
}
