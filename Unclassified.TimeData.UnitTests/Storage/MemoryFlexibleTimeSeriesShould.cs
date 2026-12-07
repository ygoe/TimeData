using Unclassified.TimeData.Storage;

namespace Unclassified.TimeData.UnitTests.Storage;

/// <summary>
/// Tests for <see cref="MemoryFlexibleTimeSeries"/>: the flexible series behaviour without any
/// file, plus the retention that counts from the latest record.
/// </summary>
[TestClass]
public class MemoryFlexibleTimeSeriesShould : FlexibleTimeSeriesShould
{
	private static TimeSeriesConfig Config(string length) => new()
	{
		Interval = Duration.Parse("P1D"),
		Length = Duration.Parse(length),
	};

	private static DateTime At(int hour, int minute) =>
		new(2024, 1, 1, hour, minute, 0, DateTimeKind.Utc);

	protected override FlexibleTimeSeries CreateSeries(string fileNamePrefix, TimeSeriesConfig config) =>
		new MemoryFlexibleTimeSeries(fileNamePrefix, config);

	/// <summary>
	/// Checks that the start time of an empty series is <see cref="DateTime.MinValue"/>.
	/// </summary>
	[TestMethod]
	public void StartAtMinValueWhenEmpty()
	{
		using var series = new MemoryFlexibleTimeSeries("test", Config("PT1H"));

		Assert.AreEqual(DateTime.MinValue, series.StartTime);
	}

	/// <summary>
	/// Checks that the start time is the configured length before the latest record, whatever the
	/// order the records were added in.
	/// </summary>
	[TestMethod]
	public void StartOneLengthBeforeLatestRecord()
	{
		using var series = new MemoryFlexibleTimeSeries("test", Config("PT1H"));

		series.AddOrUpdate(new TimeValue(At(7, 15), 2));
		series.AddOrUpdate(new TimeValue(At(6, 30), 1));

		Assert.AreEqual(At(6, 15), series.StartTime);
	}

	/// <summary>
	/// Checks that a newer record moving the start time forward drops the records before it.
	/// </summary>
	[TestMethod]
	public void DropRecordsBeforeStartTimeWhenNewerRecordIsAdded()
	{
		using var series = new MemoryFlexibleTimeSeries("test", Config("PT1H"));
		series.AddOrUpdate(new TimeValue(At(6, 0), 1));
		series.AddOrUpdate(new TimeValue(At(6, 15), 2));
		series.AddOrUpdate(new TimeValue(At(6, 30), 3));

		series.AddOrUpdate(new TimeValue(At(7, 15), 4));

		TestHelper.AssertRecords(
			[
				new TimeValue(At(6, 15), 2),
				new TimeValue(At(6, 30), 3),
				new TimeValue(At(7, 15), 4),
			],
			series.GetRange(DateTime.MinValue, DateTime.MaxValue).ToList());
	}

	/// <summary>
	/// Checks that a record before the start time is neither stored nor raised.
	/// </summary>
	[TestMethod]
	public void IgnoreRecordBeforeStartTime()
	{
		using var series = new MemoryFlexibleTimeSeries("test", Config("PT1H"));
		series.AddOrUpdate(new TimeValue(At(7, 15), 4));
		var captured = new List<TimeValue>();
		series.RecordAdded += (sender, record) => captured.Add(record);

		series.AddOrUpdate(new TimeValue(At(6, 0), 1));

		Assert.IsEmpty(captured);
		Assert.IsTrue(series.Get(At(6, 0)).IsEmpty);
	}

	/// <summary>
	/// Checks that deleting the latest record moves the start time back to one length before the
	/// remaining latest record.
	/// </summary>
	[TestMethod]
	public void MoveStartTimeBackWhenLatestRecordIsDeleted()
	{
		using var series = new MemoryFlexibleTimeSeries("test", Config("PT1H"));
		series.AddOrUpdate(new TimeValue(At(6, 30), 1));
		series.AddOrUpdate(new TimeValue(At(7, 15), 2));

		series.AddOrUpdate(TimeValue.EmptyFor(At(7, 15)));

		Assert.AreEqual(At(5, 30), series.StartTime);
	}

	/// <summary>
	/// Checks that Delete removes all records and resets the start time.
	/// </summary>
	[TestMethod]
	public void DeleteAllRecords()
	{
		using var series = new MemoryFlexibleTimeSeries("test", Config("P1D"));
		series.AddOrUpdate(new TimeValue(At(6, 0), 1));
		series.AddOrUpdate(new TimeValue(At(7, 0), 2));

		series.Delete();

		Assert.IsEmpty(series.GetRange(DateTime.MinValue, DateTime.MaxValue));
		Assert.AreEqual(DateTime.MinValue, series.StartTime);
	}

	/// <summary>
	/// Checks that a shorter length moves the start time forward and drops the records before it.
	/// </summary>
	[TestMethod]
	public void DropRecordsOutsideShorterLength()
	{
		using var series = new MemoryFlexibleTimeSeries("test", Config("P1D"));
		series.AddOrUpdate(new TimeValue(At(6, 0), 1));
		series.AddOrUpdate(new TimeValue(At(6, 30), 2));
		series.AddOrUpdate(new TimeValue(At(7, 15), 3));

		series.ChangeLength(Duration.Parse("PT1H"));

		Assert.AreEqual(Duration.Parse("PT1H"), series.Config.Length);
		Assert.AreEqual(At(6, 15), series.StartTime);
		TestHelper.AssertRecords(
			[
				new TimeValue(At(6, 30), 2),
				new TimeValue(At(7, 15), 3),
			],
			series.GetRange(DateTime.MinValue, DateTime.MaxValue).ToList());
	}

	/// <summary>
	/// Checks that the series reports no cache pages and keeps its records through Flush and
	/// releasing cache pages.
	/// </summary>
	[TestMethod]
	public void UseNoCachePages()
	{
		using var series = new MemoryFlexibleTimeSeries("test", Config("P1D"));
		series.AddOrUpdate(new TimeValue(At(6, 0), 1));

		series.Flush();
		series.ReleaseUnusedCachePages();

		Assert.AreEqual(0, series.UsedCachePages);
		Assert.AreEqual(1, series.Get(At(6, 0)).Value);
	}
}
