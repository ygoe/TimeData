using Unclassified.TimeData.Storage;

namespace Unclassified.TimeData.UnitTests.Storage;

/// <summary>
/// Shows how <see cref="FileFlexibleTimeSeries"/> rejects invalid configurations and operations.
/// </summary>
[TestClass]
public class FileFlexibleTimeSeriesShouldFailTo : FlexibleTimeSeriesShouldFailTo
{
	private TempDirectory? seriesDirectory;

	protected override FlexibleTimeSeries CreateSeries(string fileNamePrefix, TimeSeriesConfig config)
	{
		seriesDirectory ??= new TempDirectory();
		return new FileFlexibleTimeSeries(seriesDirectory.FullName, fileNamePrefix, config);
	}

	[TestCleanup]
	public void DeleteSeriesDirectory() => seriesDirectory?.Dispose();

	[TestMethod]
	[DataRow("P2M")]
	[DataRow("P1M11D")]
	[DataRow("P41D")]
	public void CreateWithTooLongInterval(string interval)
	{
		var config = new TimeSeriesConfig()
		{
			Interval = Duration.Parse(interval),
			Length = Duration.Parse("P1Y")
		};

		Assert.ThrowsExactly<ArgumentException>(() =>
		{
			using var series = CreateSeries("test", config);
		});
	}
}
