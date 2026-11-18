namespace Unclassified.TimeData.Storage;

/// <summary>
/// Base class for a time series that stores records at a fixed, aligned time grid. Concrete
/// implementations differ only in where the records are kept: <see cref="FileFixedTimeSeries"/>
/// persists them in a single ring-buffer file, <see cref="MemoryFixedTimeSeries"/> keeps them in a
/// volatile in-memory ring buffer. The grid-iteration reads (<see cref="GetRange"/>,
/// <see cref="GetLatest"/>, <see cref="GetFirst"/>) are storage-independent and implemented here in
/// terms of the abstract <see cref="TimeSeries.Get"/>.
/// </summary>
public abstract class FixedTimeSeries : TimeSeries
{
	/// <summary>
	/// Initializes a new instance of the <see cref="FixedTimeSeries"/> class.
	/// </summary>
	/// <param name="directory">The directory the series is stored in.</param>
	/// <param name="fileNamePrefix">The file name prefix of the series.</param>
	protected FixedTimeSeries(string directory, string fileNamePrefix)
		: base(directory, fileNamePrefix)
	{
	}

	/// <summary>
	/// Gets a value indicating whether this series uses universal time (UTC) to store records.
	/// Local time (non UTC) is used for intervals longer than the DST offset so that the records
	/// are properly mapped to local clock times.
	/// </summary>
	public abstract bool UseUniversalTime { get; }

	/// <summary>
	/// Gets the latest time that can be stored in this series.
	/// </summary>
	public abstract DateTime EndTime { get; }

	/// <summary>
	/// Gets the number of records that can be stored in this series.
	/// </summary>
	public long MaxRecordCount
	{
		get
		{
			if (maxRecordCount == -1)
			{
				maxRecordCount = (long)Math.Ceiling(Config.Length / Config.Interval);
			}
			return maxRecordCount;
		}
	}
	private long maxRecordCount = -1;

	/// <summary>
	/// Discards the cached <see cref="MaxRecordCount"/> so it is recomputed from the current config.
	/// </summary>
	protected void ResetMaxRecordCount() => maxRecordCount = -1;

	/// <summary>
	/// Determines whether records of a fixed time series with the given config are stored in
	/// universal time. Universal time is used for intervals at most as long as the DST offset, and
	/// local time for longer and month-based intervals, so that their records map to local clock
	/// times.
	/// </summary>
	/// <remarks>
	/// A time zone without DST has an offset of zero, so its series store every interval in local
	/// time.
	/// </remarks>
	/// <param name="config">The series configuration.</param>
	/// <returns><see langword="true"/> to store records in UTC; otherwise, <see langword="false"/>.</returns>
	protected static bool DetermineUseUniversalTime(TimeSeriesConfig config)
	{
		long dstOffsetTicks = 0;
		if (config.TimeZone.SupportsDaylightSavingTime)
		{
			dstOffsetTicks = Math.Abs(config.TimeZone.GetAdjustmentRules().Last().DaylightDelta.Ticks);
		}
		return config.Interval.Months == 0 &&
			config.Interval.Ticks <= dstOffsetTicks;
	}

	#region Time handling

	public void AdaptTimeZone(ref DateTime time) => AdaptTimeZone(ref time, UseUniversalTime);

	public void AdaptTimeZone(ref TimeValue record) => AdaptTimeZone(ref record, UseUniversalTime);

	#endregion Time handling

	#region Data access

	public override IEnumerable<TimeValue> GetRange(DateTime startTime, DateTime endTime)
	{
		ThrowIfDisposed();

		// Stop if the file is still empty
		if (StartTime == DateTime.MinValue)
			yield break;

		AdaptTimeZone(ref startTime, UseUniversalTime);
		AdaptTimeZone(ref endTime, UseUniversalTime);

		if (startTime < StartTime)
			startTime = StartTime;
		else
			startTime = Config.Interval.Ceiling(startTime);
		if (endTime > EndTime)
			endTime = EndTime;

		for (var time = startTime; time <= endTime; time += Config.Interval)
		{
			var record = Get(time);
			if (!record.IsEmpty)
				yield return record;
		}
	}

	public override IEnumerable<TimeValue> GetLatest(DateTime upToTime, int count)
	{
		ThrowIfDisposed();

		if (count <= 0)
			return [];
		if (EndTime == DateTime.MinValue)
			return [];

		AdaptTimeZone(ref upToTime, UseUniversalTime);

		if (upToTime > EndTime)
			upToTime = EndTime;
		upToTime = Config.Interval.Floor(upToTime);

		var result = new List<TimeValue>();
		for (var time = upToTime; time >= StartTime; time -= Config.Interval)
		{
			var record = Get(time);
			if (!record.IsEmpty)
			{
				result.Add(record);
				count--;
			}
			if (count == 0)
				break;
		}
		return ((IEnumerable<TimeValue>)result).Reverse();
	}

	public override IEnumerable<TimeValue> GetFirst(DateTime fromTime, int count)
	{
		ThrowIfDisposed();

		if (count <= 0)
			yield break;
		if (EndTime == DateTime.MinValue)
			yield break;

		AdaptTimeZone(ref fromTime, UseUniversalTime);

		if (fromTime < StartTime)
			fromTime = StartTime;
		else
			fromTime = Config.Interval.Ceiling(fromTime);

		for (var time = fromTime; time <= EndTime; time += Config.Interval)
		{
			var record = Get(time);
			if (!record.IsEmpty)
			{
				yield return record;
				count--;
			}
			if (count == 0)
				yield break;
		}
	}

	#endregion Data access
}
