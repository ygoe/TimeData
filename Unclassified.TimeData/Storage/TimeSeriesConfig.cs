namespace Unclassified.TimeData.Storage;

/// <summary>
/// Defines the storage format, time grid and retention of a time series.
/// </summary>
/// <remarks>
/// The configuration is immutable. Create a changed copy with the copy constructor and an object
/// initializer, e.g. <c>new TimeSeriesConfig(config) { Length = Duration.Parse("P30D") }</c>.
/// A file series stores its configuration in its files, except for the <see cref="TimeZone"/>,
/// and prefers the stored values over the given ones when it opens existing files.
/// </remarks>
public class TimeSeriesConfig
{
	private const long LongestMonthTicks = 31 * TimeSpan.TicksPerDay;
	private const long ShortestMonthTicks = 28 * TimeSpan.TicksPerDay;

	/// <summary>
	/// The configuration with all default values. It has no interval and length, so it is not valid
	/// for creating a series.
	/// </summary>
	public static TimeSeriesConfig Default { get; } = new();

	/// <summary>
	/// Initializes a new instance of the <see cref="TimeSeriesConfig"/> class with the default
	/// values, to be set with an object initializer.
	/// </summary>
	public TimeSeriesConfig()
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="TimeSeriesConfig"/> class as a copy of another
	/// configuration, to be changed with an object initializer.
	/// </summary>
	/// <param name="source">The configuration to copy.</param>
	public TimeSeriesConfig(TimeSeriesConfig source)
	{
		StorageType = source.StorageType;
		StorageFactor = source.StorageFactor;
		Interval = source.Interval;
		Length = source.Length;
		HasMinMaxValues = source.HasMinMaxValues;
		TimeZone = source.TimeZone;
	}

	/// <summary>
	/// The number format that values are stored in, by default
	/// <see cref="TimeSeriesStorageType.Float64"/>.
	/// </summary>
	/// <remarks>
	/// A smaller type makes the files smaller, at the cost of precision or range. An integer type
	/// stores the value multiplied by <see cref="StorageFactor"/>, rounded and clamped to the range
	/// of the type, so <see cref="TimeSeriesStorageType.Int16"/> with a factor of 10 stores one
	/// decimal place between -3276.8 and 3276.7. A value read back can therefore differ from the
	/// value written. The in-memory series keep the full precision.
	/// </remarks>
	public TimeSeriesStorageType StorageType { get; init; } = TimeSeriesStorageType.Float64;

	/// <summary>
	/// The factor that values are multiplied with before they are stored in an integer
	/// <see cref="StorageType"/>, and divided by when read, by default 1. It must be positive and
	/// is ignored for floating-point storage types.
	/// </summary>
	public double StorageFactor { get; init; } = 1;

	/// <summary>
	/// For fixed time series, the interval of the records.
	/// For flexible time series, the interval of the files.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The records of a fixed series lie on multiples of this interval, counted from
	/// <see cref="DateTime.MinValue"/> in the stored time zone (see
	/// <see cref="FixedTimeSeries.UseUniversalTime"/>). So an interval that divides a day evenly
	/// starts each day at midnight, and a month-based interval starts on the first of a month.
	/// </para>
	/// <para>
	/// A <see cref="FileFlexibleTimeSeries"/> needs a positive interval of at most 49 days or one
	/// month (plus up to 18 days); each file covers one interval, which also determines how much is
	/// deleted at once by <see cref="FileFlexibleTimeSeries.PurgeFiles"/>. The interval has no
	/// meaning for a <see cref="MemoryFlexibleTimeSeries"/>.
	/// </para>
	/// </remarks>
	public Duration Interval { get; init; }

	/// <summary>
	/// The total length of the time that a time series can hold.
	/// For fixed time series, this determines the file size and cannot be exceeded as newer records
	/// overwrite older records.
	/// For flexible time series, a purge process can be applied to delete older files.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The length is measured in calendar time, so <c>P1M</c> covers the previous month whatever
	/// its number of days. A fixed series can combine a length and an interval of different kinds,
	/// e.g. a length in months with an interval in hours. It then has as many slots as the longest
	/// months need, counting 31 days per month of the length or 28 days per month of the interval,
	/// and in shorter months it returns fewer records than it has slots. The interval must fit
	/// into the length in every calendar month.
	/// </para>
	/// <para>
	/// An aggregator back-fills an empty destination only as far back as the destination's length.
	/// </para>
	/// </remarks>
	public Duration Length { get; init; }

	/// <summary>
	/// Indicates whether the time series will store min and max values. If disabled, those values
	/// are ignored when adding a record and 0 when reading a record.
	/// </summary>
	/// <remarks>
	/// Storing them triples the size of the values. They are useful for a downsampled series, where
	/// <see cref="Aggregations.AverageAggregator"/> writes the range of the source values of each
	/// interval.
	/// </remarks>
	public bool HasMinMaxValues { get; init; }

	/// <summary>
	/// The time zone that non-UTC times passed to the series are interpreted in, and that the slots
	/// of a fixed series with a long interval are aligned in, by default the local time zone of the
	/// system.
	/// </summary>
	/// <remarks>
	/// The time zone is not stored in the files and always comes from the configuration given to
	/// the constructor. A fixed series that stores local times (see
	/// <see cref="FixedTimeSeries.UseUniversalTime"/>) must be opened with the same time zone every
	/// time, or its records are read at shifted times.
	/// </remarks>
	public TimeZoneInfo TimeZone { get; init; } = TimeZoneInfo.Local;

	/// <summary>
	/// Checks that the configuration can be used to create a series.
	/// </summary>
	/// <param name="isFlexible"><see langword="true"/> to check for a flexible series, which needs
	///   no record interval; <see langword="false"/> for a fixed series.</param>
	/// <exception cref="ArgumentException">A value is invalid or the values do not fit
	///   together.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><see cref="StorageFactor"/> is not
	///   positive.</exception>
	/// <remarks>
	/// The constructors of the series call this, so a host only needs it to check a configuration
	/// before using it.
	/// </remarks>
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
			if (Interval.Months != 0 && Interval.Ticks != 0)
				throw new ArgumentException("The interval must not have both months and shorter units.");
			if (IsIntervalLongerThanLength())
				throw new ArgumentException("The interval must not be longer than the length.");
		}
	}

	/// <summary>
	/// Computes the number of slots that a fixed series with this configuration needs to hold its
	/// whole <see cref="Length"/>.
	/// </summary>
	/// <remarks>
	/// Where only one of <see cref="Length"/> and <see cref="Interval"/> is given in months, the
	/// months are converted to the number of days that gives the most slots, 31 days for the
	/// length and 28 days for the interval, so that the slots cover the length in every calendar
	/// month. The extra slots in shorter months hold records older than the length, which the
	/// series does not return. The interval must not have both months and ticks set.
	/// </remarks>
	internal long GetMaxRecordCount()
	{
		if (Interval.Months == 0)
		{
			double lengthTicks = (double)Length.Months * LongestMonthTicks + Length.Ticks;
			return (long)Math.Ceiling(lengthTicks / Interval.Ticks);
		}
		if (Length.Ticks == 0)
			return (long)Math.Ceiling((double)Length.Months / Interval.Months);

		double lengthMonths = Length.Months + (double)Length.Ticks / ShortestMonthTicks;
		return (long)Math.Ceiling(lengthMonths / Interval.Months);
	}

	/// <summary>
	/// Determines whether the interval can be longer than the length in any calendar month, by
	/// comparing the longest possible interval with the shortest possible length.
	/// </summary>
	private bool IsIntervalLongerThanLength()
	{
		if (Interval.Months == 0)
			return Interval.Ticks > (double)Length.Months * ShortestMonthTicks + Length.Ticks;
		if (Interval.Months <= Length.Months)
			return false;
		return Length.Ticks < (double)(Interval.Months - Length.Months) * LongestMonthTicks;
	}
}
