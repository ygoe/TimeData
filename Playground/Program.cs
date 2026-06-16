using System.Diagnostics;
using Unclassified.TimeData;
using Unclassified.TimeData.Aggregations;
using Unclassified.TimeData.Storage;

namespace Playground;

internal class Program
{
	public static void Main()
	{
		string dir = @"C:\Source\DevTools\Unclassified.TimeData\Playground\bin\Debug\net9.0\data";

		var sourceConfig = new TimeSeriesConfig()
		{
			StorageType = TimeSeriesStorageType.Float32,
			Interval = Duration.Parse("P1D"),
			Length = Duration.Parse("P1M")
		};
		var destConfig = new TimeSeriesConfig()
		{
			StorageType = TimeSeriesStorageType.Float32,
			Interval = Duration.Parse("PT1M"),
			Length = Duration.Parse("P31D"),
			HasMinMaxValues = true
		};

		string destFileName = Path.Combine(dir, destConfig.Interval.ToString() + ".db");
		if (File.Exists(destFileName))
			File.Delete(destFileName);

		using var sourceSeries = new FileFlexibleTimeSeries(dir, "", sourceConfig);
		using var destSeries = new FileFixedTimeSeries(dir, destConfig.Interval.ToString(), destConfig);

		Console.WriteLine("Optimising source data...");
		var stopwatch = Stopwatch.StartNew();
		sourceSeries.Optimize();
		Console.WriteLine($"took {stopwatch.ElapsedMilliseconds} ms");

		Console.WriteLine("Creating aggregator...");
		stopwatch = Stopwatch.StartNew();
		using var aggregator = new AverageAggregator(sourceSeries, destSeries);
		Console.WriteLine("Aggregator created");
		Console.WriteLine($"took {stopwatch.ElapsedMilliseconds} ms");
	}
}
