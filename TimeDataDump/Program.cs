using System.Globalization;
using TimeDataDump.Util;
using Unclassified.TimeData;
using Unclassified.TimeData.Aggregations;
using Unclassified.TimeData.Storage;

namespace TimeDataDump;

internal class TempDirectory : IDisposable
{
	private readonly DirectoryInfo dirInfo;

	public TempDirectory()
	{
		dirInfo = Directory.CreateTempSubdirectory();
	}

	public string FullName => dirInfo.FullName;

	public void Dispose()
	{
		dirInfo.Delete(true);
	}
}

internal class Program
{
	public static void Main(string[] args)
	{
		using var tempDir = new TempDirectory();
		var sourceConfig = new TimeSeriesConfig()
		{
			StorageType = TimeSeriesStorageType.Float64,
			Interval = Duration.Parse("P1D"),
			Length = Duration.Parse("P7D")
		};
		var dest1Config = new TimeSeriesConfig()
		{
			StorageType = TimeSeriesStorageType.Float64,
			Interval = Duration.Parse("PT1M"),
			Length = Duration.Parse("P1D"),
			HasMinMaxValues = true
		};
		var dest2Config = new TimeSeriesConfig()
		{
			StorageType = TimeSeriesStorageType.Float64,
			Interval = Duration.Parse("PT5M"),
			Length = Duration.Parse("P1D"),
			HasMinMaxValues = true
		};
		var startTime = DateTime.UtcNow.Date.AddHours(9);

		using var sourceSeries = new FileFlexibleTimeSeries(tempDir.FullName, "src_", sourceConfig);
		using var dest1Series = new FileFixedTimeSeries(tempDir.FullName, dest1Config.Interval.ToString(), dest1Config);
		using var dest2Series = new FileFixedTimeSeries(tempDir.FullName, dest2Config.Interval.ToString(), dest2Config);

		using var aggregator1 = new AverageAggregator(sourceSeries, dest1Series);
		using var aggregator2 = new AverageAggregator(dest1Series, dest2Series);
		aggregator1.Initialize();
		aggregator2.Initialize();

		for (var time = startTime; time <= startTime.AddHours(40); time += TimeSpan.FromSeconds(15))
		{
			double value = Math.Sin(time.TimeOfDay.TotalSeconds / 86400 * (2 * Math.PI)) * 50 + 50;
			var record = new TimeValue(time, value);
			sourceSeries.AddOrUpdate(record);
		}
	}

	public static void Main2(string[] args)
	{
		var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
		culture.DateTimeFormat.ShortDatePattern = "yyyy-MM-dd";
		culture.DateTimeFormat.LongTimePattern = "HH:mm:ss.fff";
		CultureInfo.CurrentCulture = culture;

		var cmdReader = new CommandLineReader
		{
			IsCaseSensitive = false,
			AutoCompleteOptions = true
		};

		var fixedOption = cmdReader.RegisterOption("fixed");
		var flexibleOption = cmdReader.RegisterOption("flexible");
		var directoryOption = cmdReader.RegisterOption("directory", 1).Single().Required();
		var fileNamePrefixOption = cmdReader.RegisterOption("fileNamePrefix", 1).Single().Required();
		var intervalOption = cmdReader.RegisterOption("interval", 1).Single();

		try
		{
			cmdReader.Parse();
		}
		catch (Exception ex)
		{
			Console.WriteLine("Parse error: " + ex.Message);
			return;
		}

		TimeSeries timeSeries;
		TimeSeriesConfig timeSeriesConfig;
		if (fixedOption.IsSet)
		{
			timeSeriesConfig = new TimeSeriesConfig();
			timeSeries = new FileFixedTimeSeries(directoryOption.Value!, fileNamePrefixOption.Value!, timeSeriesConfig, autoConfig: true);
		}
		else if (flexibleOption.IsSet)
		{
			if (!intervalOption.IsSet)
			{
				Console.WriteLine("Must set -interval for flexible file format.");
				return;
			}
			timeSeriesConfig = new TimeSeriesConfig
			{
				Interval = Duration.Parse(intervalOption.Value!)
			};
			timeSeries = new FileFlexibleTimeSeries(directoryOption.Value!, fileNamePrefixOption.Value!, timeSeriesConfig, autoConfig: true);
		}
		else
		{
			Console.WriteLine("Must set -fixed or -flexible.");
			return;
		}

		Console.WriteLine($"StorageType: {timeSeries.Config.StorageType}");
		Console.WriteLine($"StorageFactor: {timeSeries.Config.StorageFactor}");
		Console.WriteLine($"Interval: {timeSeries.Config.Interval}");
		Console.WriteLine($"Length: {timeSeries.Config.Length}");
		Console.WriteLine($"HasMinMaxValues: {timeSeries.Config.HasMinMaxValues}");
		Console.WriteLine();

		foreach (var record in timeSeries.GetRange(DateTime.MinValue, DateTime.MaxValue))
		{
			Console.WriteLine($"{record.Time} {record.Value} {record.MinValue} {record.MaxValue} {record.Flags}");
		}
	}
}
