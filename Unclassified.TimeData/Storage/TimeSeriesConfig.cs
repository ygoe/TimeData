namespace Unclassified.TimeData.Storage;

public class TimeSeriesConfig
{
	public static TimeSeriesConfig Default { get; } = new();

	public TimeSeriesConfig()
	{
	}

	public TimeSeriesConfig(TimeSeriesConfig source)
	{
		StorageType = source.StorageType;
		StorageFactor = source.StorageFactor;
		Interval = source.Interval;
		Length = source.Length;
		HasMinMaxValues = source.HasMinMaxValues;
		TimeZone = source.TimeZone;
	}

	public TimeSeriesStorageType StorageType { get; init; } = TimeSeriesStorageType.Float64;

	public double StorageFactor { get; init; } = 1;

	/// <summary>
	/// For fixed time series, the interval of the records.
	/// For flexible time series, the interval of the files.
	/// </summary>
	public Duration Interval { get; init; }

	/// <summary>
	/// The total length of the time that a time series can hold.
	/// For fixed time series, this determines the file size and cannot be exceeded as newer records
	/// overwrite older records.
	/// For flexible time series, a purge process can be applied to delete older files.
	/// </summary>
	public Duration Length { get; init; }

	/// <summary>
	/// Indicates whether the time series will store min and max values. If disabled, those values
	/// are ignored when adding a record and 0 when reading a record.
	/// </summary>
	public bool HasMinMaxValues { get; init; }

	public TimeZoneInfo TimeZone { get; init; } = TimeZoneInfo.Local;

	public void Validate(bool isFlexible)
	{
		switch (StorageType)
		{
			case TimeSeriesStorageType.Int8:
			case TimeSeriesStorageType.Int16:
			case TimeSeriesStorageType.Int32:
			case TimeSeriesStorageType.Float16:
			case TimeSeriesStorageType.Float32:
			case TimeSeriesStorageType.Float64:
				break;
			default:
				throw new ArgumentException("Invalid storage type value.");
		}

		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(StorageFactor);

		if (Length == Duration.Zero || Length.IsAnyNegative)
			throw new ArgumentException("The length must not be negative or zero.");

		if (isFlexible)
		{
			if (Interval.IsAnyNegative)
				throw new ArgumentException("The interval must not be negative.");
		}
		else
		{
			if (Interval == Duration.Zero || Interval.IsAnyNegative)
				throw new ArgumentException("The interval must not be negative or zero.");

			try
			{
				long maxRecordCount = (long)Math.Ceiling(Length / Interval);
			}
			catch (InvalidOperationException)
			{
				throw new ArgumentException("Length and interval must be of the same duration kind (only ticks or months).");
			}

			if (Interval.Ticks > Length.Ticks ||
				Interval.Months > Length.Months)
				throw new ArgumentException("The interval must not be longer than the length.");
		}
	}
}
