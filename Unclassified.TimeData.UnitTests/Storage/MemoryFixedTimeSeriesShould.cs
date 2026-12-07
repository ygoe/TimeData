using System.Globalization;
using Unclassified.TimeData.Storage;

namespace Unclassified.TimeData.UnitTests.Storage;

/// <summary>
/// Tests for <see cref="MemoryFixedTimeSeries"/>, mirroring the fixed-grid semantics of
/// <see cref="FileFixedTimeSeries"/> but without any file.
/// </summary>
[TestClass]
public class MemoryFixedTimeSeriesShould
{
	private static TimeSeriesConfig Config(string interval, string length) => new()
	{
		StorageType = TimeSeriesStorageType.Float64,
		Interval = Duration.Parse(interval),
		Length = Duration.Parse(length),
	};

	private static DateTime Anchor => TestHelper.TestAnchorDate;

	private static DateTime ParseUtcDate(string date) => DateTime.ParseExact(
		date,
		"yyyy-MM-dd",
		CultureInfo.InvariantCulture,
		DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);

	/// <summary>
	/// Checks that a stored record is read back with its value and flags.
	/// </summary>
	[TestMethod]
	public void StoreAndReadRecord()
	{
		using var series = new MemoryFixedTimeSeries("test", Config("PT1M", "PT10M"));
		series.AddOrUpdate(new TimeValue(Anchor, 10, TimeValueFlags.Good));

		TestHelper.AssertRecord(new TimeValue(Anchor, 10, TimeValueFlags.Good), series.Get(Anchor));
	}

	/// <summary>
	/// Checks that reading a slot without a record returns an empty record.
	/// </summary>
	[TestMethod]
	public void ReturnEmptyForMissingTime()
	{
		using var series = new MemoryFixedTimeSeries("test", Config("PT1M", "PT10M"));
		series.AddOrUpdate(new TimeValue(Anchor, 10));

		Assert.IsTrue(series.Get(Anchor + Duration.Parse("PT1M")).IsEmpty);
	}

	/// <summary>
	/// Checks that an empty series has no start time and returns no records.
	/// </summary>
	[TestMethod]
	public void ReturnEmptyWhenNoData()
	{
		using var series = new MemoryFixedTimeSeries("test", Config("PT1M", "PT10M"));

		Assert.AreEqual(DateTime.MinValue, series.StartTime);
		Assert.IsTrue(series.Get(Anchor).IsEmpty);
		Assert.IsEmpty(series.GetLatest(DateTime.MaxValue, 1));
	}

	/// <summary>
	/// Checks that a record at the time of a stored one replaces it.
	/// </summary>
	[TestMethod]
	public void OverwriteRecordAtSameTime()
	{
		using var series = new MemoryFixedTimeSeries("test", Config("PT1M", "PT10M"));
		series.AddOrUpdate(new TimeValue(Anchor, 10));
		series.AddOrUpdate(new TimeValue(Anchor, 20));

		Assert.AreEqual(20, series.Get(Anchor).Value);
	}

	/// <summary>
	/// Checks that a length that is no multiple of the interval keeps every record within it.
	/// </summary>
	[TestMethod]
	public void KeepAllRecordsOfLengthNotMultipleOfInterval()
	{
		using var series = new MemoryFixedTimeSeries("test", Config("PT3M", "PT10M"));
		var step = Duration.Parse("PT3M");
		series.AddOrUpdate(new TimeValue(Anchor, 10));
		series.AddOrUpdate(new TimeValue(Anchor + step * 3, 40));

		var records = series.GetRange(DateTime.MinValue, DateTime.MaxValue).ToList();

		TestHelper.AssertRecords(
			[
				new TimeValue(Anchor, 10),
				new TimeValue(Anchor + step * 3, 40),
			],
			records);
	}

	/// <summary>
	/// Checks that GetFirst returns the oldest record when the length is no multiple of the
	/// interval.
	/// </summary>
	[TestMethod]
	public void ReturnFirstRecordOfLengthNotMultipleOfInterval()
	{
		using var series = new MemoryFixedTimeSeries("test", Config("PT3M", "PT10M"));
		var step = Duration.Parse("PT3M");
		series.AddOrUpdate(new TimeValue(Anchor, 10));
		series.AddOrUpdate(new TimeValue(Anchor + step * 3, 40));

		var records = series.GetFirst(DateTime.MinValue, 1).ToList();

		TestHelper.AssertRecords([new TimeValue(Anchor, 10)], records);
	}

	/// <summary>
	/// Checks that the number of slots fits the length in the longest months, also when length and
	/// interval are of different kinds.
	/// </summary>
	[TestMethod]
	[DataRow("PT1H", "P1D", 24)]
	[DataRow("PT1H", "P1M", 744)]
	[DataRow("P1D", "P1M", 31)]
	[DataRow("P1D", "P1M15D", 46)]
	[DataRow("P1M", "P1Y", 12)]
	[DataRow("P1M", "P2000D", 72)]
	[DataRow("P1M", "P1Y15D", 13)]
	public void ProvideSlotsForLongestMonths(string interval, string length, long expectedCount)
	{
		using var series = new MemoryFixedTimeSeries("test", Config(interval, length));

		Assert.AreEqual(expectedCount, series.MaxRecordCount);
	}

	/// <summary>
	/// Checks that a length of another duration kind than the interval returns only the records
	/// within the exact calendar length before the latest record.
	/// </summary>
	[TestMethod]
	// A month has 31 days in March and 28 days in February 2025
	[DataRow("P1D", "P1M", "2025-03-31", "2025-03-01")]
	[DataRow("P1D", "P1M", "2025-03-15", "2025-02-16")]
	[DataRow("P1M", "P100D", "2025-12-01", "2025-09-01")]
	public void KeepCalendarLengthWithIntervalOfOtherKind(
		string interval,
		string length,
		string latestTime,
		string expectedFirstTime)
	{
		var config = new TimeSeriesConfig(Config(interval, length)) { TimeZone = TimeZoneInfo.Utc };
		using var series = new MemoryFixedTimeSeries("test", config);
		var step = Duration.Parse(interval);
		var latest = ParseUtcDate(latestTime);
		for (var time = new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc); time <= latest; time += step)
		{
			series.AddOrUpdate(new TimeValue(time, time.DayOfYear));
		}

		var records = series.GetRange(DateTime.MinValue, DateTime.MaxValue).ToList();

		var expected = new List<TimeValue>();
		for (var time = ParseUtcDate(expectedFirstTime); time <= latest; time += step)
		{
			expected.Add(new TimeValue(time, time.DayOfYear));
		}
		TestHelper.AssertRecords(expected, records);
	}

	/// <summary>
	/// Checks that GetRange returns the records in ascending time order, whatever the order they
	/// were added in.
	/// </summary>
	[TestMethod]
	public void ReturnRecordsInRangeAscending()
	{
		using var series = new MemoryFixedTimeSeries("test", Config("PT1M", "PT10M"));
		var step = Duration.Parse("PT1M");
		series.AddOrUpdate(new TimeValue(Anchor, 10));
		series.AddOrUpdate(new TimeValue(Anchor + step * 2, 30));
		series.AddOrUpdate(new TimeValue(Anchor + step, 20));

		var records = series.GetRange(Anchor, Anchor + step * 2).ToList();

		TestHelper.AssertRecords(
			[
				new TimeValue(Anchor, 10),
				new TimeValue(Anchor + step, 20),
				new TimeValue(Anchor + step * 2, 30),
			],
			records);
	}

	/// <summary>
	/// Checks that GetLatest and GetFirst return the requested number of records in ascending order.
	/// </summary>
	[TestMethod]
	public void ReturnLatestAndFirstRecords()
	{
		using var series = new MemoryFixedTimeSeries("test", Config("PT1M", "PT10M"));
		var step = Duration.Parse("PT1M");
		series.AddOrUpdate(new TimeValue(Anchor, 10));
		series.AddOrUpdate(new TimeValue(Anchor + step, 20));
		series.AddOrUpdate(new TimeValue(Anchor + step * 2, 30));

		var latest = series.GetLatest(Anchor + step * 2, 2).ToList();
		var first = series.GetFirst(Anchor, 2).ToList();

		TestHelper.AssertRecords([new TimeValue(Anchor + step, 20), new TimeValue(Anchor + step * 2, 30)], latest);
		TestHelper.AssertRecords([new TimeValue(Anchor, 10), new TimeValue(Anchor + step, 20)], first);
	}

	/// <summary>
	/// Checks that a record past the end of the window erases the oldest slot.
	/// </summary>
	[TestMethod]
	public void EraseOldSlotsWhenWindowShiftsForward()
	{
		using var series = new MemoryFixedTimeSeries("test", Config("PT1M", "PT3M"));
		var step = Duration.Parse("PT1M");
		series.AddOrUpdate(new TimeValue(Anchor, 10));
		series.AddOrUpdate(new TimeValue(Anchor + step, 20));
		series.AddOrUpdate(new TimeValue(Anchor + step * 2, 30));
		// Advancing one more step shifts the window so the oldest slot falls out
		series.AddOrUpdate(new TimeValue(Anchor + step * 3, 40));

		Assert.IsTrue(series.Get(Anchor).IsEmpty);
		Assert.AreEqual(20, series.Get(Anchor + step).Value);
		Assert.AreEqual(40, series.Get(Anchor + step * 3).Value);
	}

	/// <summary>
	/// Checks that a DoNotPersist record raises RecordAdded but is not stored and does not move the
	/// window.
	/// </summary>
	[TestMethod]
	public void EmitButNotStoreWithDoNotPersist()
	{
		using var series = new MemoryFixedTimeSeries("test", Config("PT1M", "PT10M"));

		var captured = new List<TimeValue>();
		series.RecordAdded += (sender, record) => captured.Add(record);

		series.AddOrUpdate(new TimeValue(Anchor, 42), ProcessingFlags.DoNotPersist);

		// The event was raised
		Assert.HasCount(1, captured);
		Assert.AreEqual(42, captured[0].Value);

		// But nothing was stored and the window did not advance
		Assert.IsTrue(series.Get(Anchor).IsEmpty);
		Assert.AreEqual(DateTime.MinValue, series.EndTime);
	}

	/// <summary>
	/// Checks that a record added in local, unspecified or UTC time reads back in UTC, for short and
	/// long intervals and time zones with and without daylight saving time.
	/// </summary>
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
		var timeZone = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
		var config = new TimeSeriesConfig()
		{
			StorageType = TimeSeriesStorageType.Float64,
			Interval = Duration.Parse(interval),
			Length = Duration.Parse(length),
			TimeZone = timeZone
		};
		var time = new DateTime(2024, 1, 10, hour, 0, 0, kind);

		using var series = new MemoryFixedTimeSeries("test", config);

		series.AddOrUpdate(new TimeValue(time, 123.45));

		// A record added in local time must read back in universal time, even for the long intervals
		// where the fixed series stores local clock times (UseUniversalTime == false).
		var recordUtc = new TimeValue(time, 123.45).ToUniversalTime(timeZone);
		var readRecord = series.Get(time);
		TestHelper.AssertRecord(recordUtc, readRecord);
		Assert.AreEqual(DateTimeKind.Utc, readRecord.Time.Kind);
	}
}
