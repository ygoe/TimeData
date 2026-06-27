using Unclassified.TimeData.Storage;
using Unclassified.TimeData.UnitTests.Helpers;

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

	[TestMethod]
	public void StoreAndReadRecord()
	{
		using var series = new MemoryFixedTimeSeries("test", Config("PT1M", "PT10M"));
		series.AddOrUpdate(new TimeValue(Anchor, 10, TimeValueFlags.Good));

		TestHelper.AssertRecord(new TimeValue(Anchor, 10, TimeValueFlags.Good), series.Get(Anchor));
	}

	[TestMethod]
	public void ReturnEmptyForMissingTime()
	{
		using var series = new MemoryFixedTimeSeries("test", Config("PT1M", "PT10M"));
		series.AddOrUpdate(new TimeValue(Anchor, 10));

		Assert.IsTrue(series.Get(Anchor + Duration.Parse("PT1M")).IsEmpty);
	}

	[TestMethod]
	public void ReturnEmptyWhenNoData()
	{
		using var series = new MemoryFixedTimeSeries("test", Config("PT1M", "PT10M"));

		Assert.AreEqual(DateTime.MinValue, series.StartTime);
		Assert.IsTrue(series.Get(Anchor).IsEmpty);
		Assert.IsFalse(series.GetLatest(DateTime.MaxValue, 1).Any());
	}

	[TestMethod]
	public void OverwriteRecordAtSameTime()
	{
		using var series = new MemoryFixedTimeSeries("test", Config("PT1M", "PT10M"));
		series.AddOrUpdate(new TimeValue(Anchor, 10));
		series.AddOrUpdate(new TimeValue(Anchor, 20));

		Assert.AreEqual(20, series.Get(Anchor).Value);
	}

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

	[TestMethod]
	public void EmitButNotStoreWithDoNotPersist()
	{
		using var series = new MemoryFixedTimeSeries("test", Config("PT1M", "PT10M"));

		var captured = new List<TimeValue>();
		series.RecordAdded += (sender, record) => captured.Add(record);

		series.AddOrUpdate(new TimeValue(Anchor, 42), ProcessingFlags.DoNotPersist);

		// The event was raised
		Assert.AreEqual(1, captured.Count);
		Assert.AreEqual(42, captured[0].Value);

		// But nothing was stored and the window did not advance
		Assert.IsTrue(series.Get(Anchor).IsEmpty);
		Assert.AreEqual(DateTime.MinValue, series.EndTime);
	}
}
