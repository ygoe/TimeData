using Unclassified.TimeData.Storage;

namespace Unclassified.TimeData.UnitTests.Storage;

/// <summary>
/// Shows how <see cref="FileFixedTimeSeries"/> rejects invalid configurations and operations.
/// </summary>
[TestClass]
public class FileFixedTimeSeriesShouldFailTo
{
	private static readonly TimeSeriesConfig quarterHourConfig = new()
	{
		StorageType = TimeSeriesStorageType.Int16,
		Interval = Duration.Parse("PT15M"),
		Length = Duration.Parse("P1D")
	};

	/// <summary>
	/// Checks that creating a series without a storage type, with a negative interval or length, or
	/// with an interval that can be longer than the length throws an
	/// <see cref="ArgumentException"/>.
	/// </summary>
	[TestMethod]
	[DataRow(TimeSeriesStorageType.None, "PT5M", "PT1H")]
	[DataRow(TimeSeriesStorageType.Int16, "-PT5M", "PT1H")]
	[DataRow(TimeSeriesStorageType.Int16, "PT5M", "-PT1H")]
	[DataRow(TimeSeriesStorageType.Int16, "P2D", "P1D")]
	[DataRow(TimeSeriesStorageType.Int16, "P2M", "P1M")]
	// Longer than the length in February
	[DataRow(TimeSeriesStorageType.Int16, "P29D", "P1M")]
	// Longer than the length in a month with 31 days
	[DataRow(TimeSeriesStorageType.Int16, "P1M", "P30D")]
	[DataRow(TimeSeriesStorageType.Int16, "P2M", "P1M30D")]
	[DataRow(TimeSeriesStorageType.Int16, "P1M1D", "P1Y")]
	public void CreateWithInvalidConfig(TimeSeriesStorageType storageType, string interval, string length)
	{
		using var tempDir = new TempDirectory();
		var config = new TimeSeriesConfig()
		{
			StorageType = storageType,
			Interval = Duration.Parse(interval),
			Length = Duration.Parse(length)
		};

		Assert.ThrowsExactly<ArgumentException>(() =>
		{
			using var series = new FileFixedTimeSeries(tempDir.FullName, "test", config);
		});
	}

	/// <summary>
	/// Checks that creating a series with a storage factor of zero or below throws an
	/// <see cref="ArgumentOutOfRangeException"/>.
	/// </summary>
	[TestMethod]
	[DataRow(0)]
	[DataRow(-1)]
	public void CreateWithInvalidStorageFactor(double storageFactor)
	{
		using var tempDir = new TempDirectory();
		var config = new TimeSeriesConfig()
		{
			StorageType = TimeSeriesStorageType.Int16,
			StorageFactor = storageFactor,
			Interval = Duration.Parse("PT5M"),
			Length = Duration.Parse("PT1H")
		};

		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
		{
			using var series = new FileFixedTimeSeries(tempDir.FullName, "test", config);
		});
	}

	/// <summary>
	/// Checks that adding a record at a time off the interval grid throws an
	/// <see cref="ArgumentException"/>.
	/// </summary>
	[TestMethod]
	[DataRow(0, 2)]
	[DataRow(1, 0)]
	[DataRow(5, 0)]
	public void AddUnalignedTime(int minute, int second)
	{
		using var tempDir = new TempDirectory();
		using var series = new FileFixedTimeSeries(tempDir.FullName, "test", quarterHourConfig);

		Assert.ThrowsExactly<ArgumentException>(() => series.AddOrUpdate(
			new TimeValue(new DateTime(2024, 1, 1, 6, minute, second, DateTimeKind.Utc), 12)));
	}

	/// <summary>
	/// Checks that adding a DoNotPersist record off the interval grid also throws an
	/// <see cref="ArgumentException"/>.
	/// </summary>
	[TestMethod]
	public void AddUnalignedDoNotPersistRecord()
	{
		using var tempDir = new TempDirectory();
		using var series = new FileFixedTimeSeries(tempDir.FullName, "test", quarterHourConfig);

		Assert.ThrowsExactly<ArgumentException>(() => series.AddOrUpdate(
			new TimeValue(new DateTime(2024, 1, 1, 6, 5, 0, DateTimeKind.Utc), 12),
			ProcessingFlags.DoNotPersist));
	}

	/// <summary>
	/// Checks that writing or reading after Dispose throws an
	/// <see cref="ObjectDisposedException"/>.
	/// </summary>
	[TestMethod]
	public void AccessAfterDispose()
	{
		using var tempDir = new TempDirectory();
		var series = new FileFixedTimeSeries(tempDir.FullName, "test", quarterHourConfig);

		series.Dispose();

		Assert.ThrowsExactly<ObjectDisposedException>(() => series.AddOrUpdate(
			new TimeValue(new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc), 12)));
		Assert.ThrowsExactly<ObjectDisposedException>(() => series.Get(
			new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc)));
		Assert.ThrowsExactly<ObjectDisposedException>(() => series.GetRange(
			new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc),
			new DateTime(2024, 1, 2, 0, 0, 0, DateTimeKind.Utc)).ToList());
	}

	/// <summary>
	/// Checks that reopening a file with a different interval throws an
	/// <see cref="InvalidOperationException"/>, also with allowRecreate, and releases the file.
	/// </summary>
	[TestMethod]
	public void ReopenWithDifferentInterval()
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

		Assert.ThrowsExactly<InvalidOperationException>(() =>
			new FileFixedTimeSeries(tempDir.FullName, "test", otherConfig, allowRecreate: true));

		// The rejected instance has released the file
		File.Delete(series.fileName);
	}
}
