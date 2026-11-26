using Unclassified.TimeData.Storage;

namespace Unclassified.TimeData.UnitTests.Storage;

/// <summary>
/// Failure tests that every <see cref="FlexibleTimeSeries"/> implementation must pass, as seen
/// through the <see cref="TimeSeries"/> members. Each implementation runs them in a derived test
/// class that creates its series.
/// </summary>
public abstract class FlexibleTimeSeriesShouldFailTo
{
	private static readonly TimeSeriesConfig dailyConfig = new()
	{
		Interval = Duration.Parse("P1D"),
		Length = Duration.Parse("P31D")
	};

	/// <summary>
	/// Creates the series under test. The test disposes it.
	/// </summary>
	protected abstract FlexibleTimeSeries CreateSeries(string fileNamePrefix, TimeSeriesConfig config);

	// TODO: This is almost the same as in FileFixedTimeSeriesShouldFailTo
	[TestMethod]
	[DataRow(TimeSeriesStorageType.None, "PT5M", "PT1H")]
	[DataRow(TimeSeriesStorageType.Int16, "-PT5M", "PT1H")]
	[DataRow(TimeSeriesStorageType.Int16, "PT5M", "-PT1H")]
	public void CreateWithInvalidConfig(TimeSeriesStorageType storageType, string interval, string length)
	{
		var config = new TimeSeriesConfig()
		{
			StorageType = storageType,
			Interval = Duration.Parse(interval),
			Length = Duration.Parse(length)
		};

		Assert.ThrowsExactly<ArgumentException>(() =>
		{
			using var series = CreateSeries("test", config);
		});
	}

	[TestMethod]
	[DataRow(0)]
	[DataRow(-1)]
	public void CreateWithInvalidStorageFactor(double storageFactor)
	{
		var config = new TimeSeriesConfig()
		{
			StorageType = TimeSeriesStorageType.Int16,
			StorageFactor = storageFactor,
			Interval = Duration.Parse("PT5M"),
			Length = Duration.Parse("PT1H")
		};

		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
		{
			using var series = CreateSeries("test", config);
		});
	}

	[TestMethod]
	public void AddDoNotPersistRecordWithInvalidValue()
	{
		using var series = CreateSeries("", dailyConfig);

		Assert.ThrowsExactly<InvalidOperationException>(() => series.AddOrUpdate(
			new TimeValue(new DateTime(2024, 1, 1, 6, 0, 0, DateTimeKind.Utc), double.NaN),
			ProcessingFlags.DoNotPersist));
	}

	[TestMethod]
	public void PropagateRecordInDirectSelfCycle()
	{
		using var series = CreateSeries("self", dailyConfig);

		series.RecordAdded += (sender, record) =>
		{
			// A handler that writes back into the same series it is subscribed to is a cycle.
			// The value cap is a safety net so a broken guard fails as a bounded recursion here
			// rather than a test-process-killing stack overflow.
			if (record.Value < 100)
				series.AddOrUpdate(new TimeValue(record.Time, record.Value + 1), ProcessingFlags.DoNotPersist);
		};

		var t = new DateTime(2024, 1, 1, 6, 0, 0, DateTimeKind.Utc);
		var ex = Assert.ThrowsExactly<CyclicSeriesDependencyException>(
			() => series.AddOrUpdate(new TimeValue(t, 1)));

		// The reported cycle is the same series re-entered
		Assert.AreEqual(2, ex.Cycle.Count);
		Assert.AreSame(series, ex.Cycle[0]);
		Assert.AreSame(series, ex.Cycle[^1]);
	}

	[TestMethod]
	public void PropagateRecordInIndirectCycle()
	{
		using var seriesA = CreateSeries("A", dailyConfig);
		using var seriesB = CreateSeries("B", dailyConfig);

		// A -> B -> A
		seriesA.RecordAdded += (sender, record) =>
			seriesB.AddOrUpdate(new TimeValue(record.Time, record.Value), ProcessingFlags.DoNotPersist);
		seriesB.RecordAdded += (sender, record) =>
			seriesA.AddOrUpdate(new TimeValue(record.Time, record.Value), ProcessingFlags.DoNotPersist);

		var t = new DateTime(2024, 1, 1, 6, 0, 0, DateTimeKind.Utc);
		var ex = Assert.ThrowsExactly<CyclicSeriesDependencyException>(
			() => seriesA.AddOrUpdate(new TimeValue(t, 1)));

		CollectionAssert.AreEqual(new[] { seriesA, seriesB, seriesA }, ex.Cycle.ToArray());
	}

	[TestMethod]
	public void PropagateRecordInCycleThroughBufferedFlushes()
	{
		using var seriesA = CreateSeries("A", dailyConfig);
		using var seriesB = CreateSeries("B", dailyConfig);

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
		var ex = Assert.ThrowsExactly<CyclicSeriesDependencyException>(
			() => seriesA.AddOrUpdate(new TimeValue(t, 1)));

		CollectionAssert.AreEqual(new[] { seriesA, seriesB, seriesA }, ex.Cycle.ToArray());
	}

	[TestMethod]
	public void ConnectDownstreamToItself()
	{
		using var a = CreateSeries("A", dailyConfig);

		var ex = Assert.ThrowsExactly<CyclicSeriesDependencyException>(() => a.ConnectDownstream(a));

		CollectionAssert.AreEqual(new[] { a, a }, ex.Cycle.ToArray());
	}

	[TestMethod]
	public void ConnectDownstreamEdgeThatClosesLongerCycle()
	{
		using var a = CreateSeries("A", dailyConfig);
		using var b = CreateSeries("B", dailyConfig);
		using var c = CreateSeries("C", dailyConfig);
		a.ConnectDownstream(b);
		b.ConnectDownstream(c);

		// C -> A closes A -> B -> C -> A
		var ex = Assert.ThrowsExactly<CyclicSeriesDependencyException>(() => c.ConnectDownstream(a));

		CollectionAssert.AreEqual(new[] { c, a, b, c }, ex.Cycle.ToArray());
	}
}
