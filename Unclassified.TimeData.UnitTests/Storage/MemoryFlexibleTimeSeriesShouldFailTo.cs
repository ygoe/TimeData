using Unclassified.TimeData.Storage;

namespace Unclassified.TimeData.UnitTests.Storage;

/// <summary>
/// Shows how <see cref="MemoryFlexibleTimeSeries"/> rejects invalid configurations and operations.
/// </summary>
[TestClass]
public class MemoryFlexibleTimeSeriesShouldFailTo : FlexibleTimeSeriesShouldFailTo
{
	private static readonly TimeSeriesConfig dailyConfig = new()
	{
		Interval = Duration.Parse("P1D"),
		Length = Duration.Parse("P1D"),
	};

	private static DateTime At(int hour, int minute) =>
		new(2024, 1, 1, hour, minute, 0, DateTimeKind.Utc);

	protected override FlexibleTimeSeries CreateSeries(string fileNamePrefix, TimeSeriesConfig config) =>
		new MemoryFlexibleTimeSeries(fileNamePrefix, config);

	/// <summary>
	/// Checks that changing the length to zero throws an <see cref="ArgumentException"/>.
	/// </summary>
	[TestMethod]
	public void ChangeLengthToZero()
	{
		using var series = new MemoryFlexibleTimeSeries("test", dailyConfig);

		Assert.ThrowsExactly<ArgumentException>(() => series.ChangeLength(Duration.Zero));
	}

	/// <summary>
	/// Checks that writing or reading after Dispose throws an
	/// <see cref="ObjectDisposedException"/>.
	/// </summary>
	[TestMethod]
	public void AccessAfterDispose()
	{
		var series = new MemoryFlexibleTimeSeries("test", dailyConfig);

		series.Dispose();

		Assert.ThrowsExactly<ObjectDisposedException>(() => series.AddOrUpdate(new TimeValue(At(6, 0), 1)));
		Assert.ThrowsExactly<ObjectDisposedException>(() => series.Get(At(6, 0)));
		Assert.ThrowsExactly<ObjectDisposedException>(() => series.GetRange(At(6, 0), At(7, 0)));
	}
}
