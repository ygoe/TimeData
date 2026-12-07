using Unclassified.TimeData.Storage;

namespace Unclassified.TimeData.UnitTests.Storage;

/// <summary>
/// Shows how <see cref="FileFlexibleTimeSeries"/> rejects invalid configurations and operations.
/// </summary>
[TestClass]
public class FileFlexibleTimeSeriesShouldFailTo : FlexibleTimeSeriesShouldFailTo
{
	private static readonly TimeSeriesConfig dailyConfig = new()
	{
		Interval = Duration.Parse("P1D"),
		Length = Duration.Parse("P31D")
	};

	private static readonly DateTime recordTime = new(2024, 1, 1, 6, 0, 0, DateTimeKind.Utc);

	private TempDirectory? seriesDirectory;

	protected override FlexibleTimeSeries CreateSeries(string fileNamePrefix, TimeSeriesConfig config)
	{
		seriesDirectory ??= new TempDirectory();
		return new FileFlexibleTimeSeries(seriesDirectory.FullName, fileNamePrefix, config);
	}

	[TestCleanup]
	public void DeleteSeriesDirectory() => seriesDirectory?.Dispose();

	/// <summary>
	/// Checks that creating a series with a file interval of more than one month throws an
	/// <see cref="ArgumentException"/>.
	/// </summary>
	[TestMethod]
	[DataRow("P2M")]
	[DataRow("P1M19D")]
	[DataRow("P50D")]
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

	/// <summary>
	/// Checks that reading a file with a wrong signature throws a <see cref="FormatException"/>.
	/// </summary>
	[TestMethod]
	public void ReadFileWithWrongSignature()
	{
		using var tempDir = WriteFileAndCorruptHeader(offset: 0, [(byte)'X']);
		using var series = new FileFlexibleTimeSeries(tempDir.FullName, "", dailyConfig);

		Assert.ThrowsExactly<FormatException>(() => series.Get(recordTime));
	}

	/// <summary>
	/// Checks that reading a file with an unknown format version throws a
	/// <see cref="NotSupportedException"/>.
	/// </summary>
	[TestMethod]
	public void ReadFileWithUnsupportedVersion()
	{
		// The version follows the 6-byte signature
		using var tempDir = WriteFileAndCorruptHeader(offset: 6, [2]);
		using var series = new FileFlexibleTimeSeries(tempDir.FullName, "", dailyConfig);

		Assert.ThrowsExactly<NotSupportedException>(() => series.Get(recordTime));
	}

	/// <summary>
	/// Checks that reading a file whose header start time does not match its file name throws an
	/// <see cref="InvalidOperationException"/>.
	/// </summary>
	[TestMethod]
	public void ReadFileWithWrongStartTime()
	{
		// The start time follows signature, version, storage type and storage factor
		var otherStartTime = new DateTime(2024, 1, 2, 0, 0, 0, DateTimeKind.Utc);
		using var tempDir = WriteFileAndCorruptHeader(offset: 16, BitConverter.GetBytes(otherStartTime.Ticks));
		using var series = new FileFlexibleTimeSeries(tempDir.FullName, "", dailyConfig);

		Assert.ThrowsExactly<InvalidOperationException>(() => series.Get(recordTime));
	}

	/// <summary>
	/// Writes one record at <see cref="recordTime"/> into a new directory and overwrites part of the
	/// header of its file.
	/// </summary>
	private static TempDirectory WriteFileAndCorruptHeader(int offset, byte[] bytes)
	{
		var tempDir = new TempDirectory();
		using (var series = new FileFlexibleTimeSeries(tempDir.FullName, "", dailyConfig))
		{
			series.AddOrUpdate(new TimeValue(recordTime, 1));
		}
		string fileName = Path.Combine(tempDir.FullName, "2024-01-01.db");
		using var file = File.Open(fileName, FileMode.Open, FileAccess.ReadWrite);
		file.Position = offset;
		file.Write(bytes);
		return tempDir;
	}
}
