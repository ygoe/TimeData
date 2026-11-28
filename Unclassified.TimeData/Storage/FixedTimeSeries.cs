namespace Unclassified.TimeData.Storage;

/// <summary>
/// Base class for a time series that stores records at a fixed, aligned time grid. Concrete
/// implementations differ only in where the records are kept: <see cref="FileFixedTimeSeries"/>
/// persists them in a single ring-buffer file, <see cref="MemoryFixedTimeSeries"/> keeps them in a
/// volatile in-memory ring buffer. The grid-iteration reads (<see cref="GetRange"/>,
/// <see cref="GetLatest"/>, <see cref="GetFirst"/>) are storage-independent and implemented here in
/// terms of the abstract <see cref="TimeSeries.Get"/>.
/// </summary>
/// <remarks>
/// <para>
/// The series holds <see cref="MaxRecordCount"/> slots that end at the latest record written
/// (<see cref="EndTime"/>). A record later than that moves the window forward and clears the slots
/// that it passes over, so older records drop out. A record at or before
/// <see cref="TimeSeries.StartTime"/> is ignored without an error. Every record time must be
/// aligned to <see cref="TimeSeriesConfig.Interval"/>; <see cref="TimeSeries.Get"/> returns an
/// empty record for a time that is not.
/// </para>
/// <para>
/// This is the destination type of all aggregators. An interval aggregator stamps each record at
/// the start of its interval, a moving aggregator at the end of its window.
/// </para>
/// </remarks>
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
	/// <remarks>
	/// A time zone without DST has an offset of zero, so its series store every interval in local
	/// time. A series that stores local times must always be opened with the same
	/// <see cref="TimeSeriesConfig.TimeZone"/>.
	/// </remarks>
	public abstract bool UseUniversalTime { get; }

	/// <summary>
	/// Gets the time of the latest slot, which is the latest record time written so far, or
	/// <see cref="DateTime.MinValue"/> while the series is empty.
	/// </summary>
	/// <remarks>
	/// A later record can still be written; it moves the window forward. The time is in the time
	/// zone that the series stores its records in (see <see cref="UseUniversalTime"/>).
	/// </remarks>
	public abstract DateTime EndTime { get; }

	/// <summary>
	/// Gets the number of records that can be stored in this series.
	/// </summary>
	/// <remarks>
	/// Where only one of <see cref="TimeSeriesConfig.Length"/> and
	/// <see cref="TimeSeriesConfig.Interval"/> is given in months, this is the number needed in the
	/// longest months, so it can be larger than the number of records that the series returns.
	/// </remarks>
	public long MaxRecordCount
	{
		get
		{
			if (maxRecordCount == -1)
			{
				maxRecordCount = Config.GetMaxRecordCount();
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

	/// <summary>
	/// Converts a time to the time zone that this series stores its records in (see
	/// <see cref="UseUniversalTime"/>), e.g. to align it to the interval with
	/// <see cref="Duration.Floor"/>.
	/// </summary>
	/// <param name="time">The time to convert. It is treated as UTC if its
	///   <see cref="DateTime.Kind"/> is <see cref="DateTimeKind.Utc"/>, otherwise as local time in
	///   the configured time zone.</param>
	public void AdaptTimeZone(ref DateTime time) => AdaptTimeZone(ref time, UseUniversalTime);

	/// <summary>
	/// Converts the time of a record to the time zone that this series stores its records in (see
	/// <see cref="UseUniversalTime"/>).
	/// </summary>
	/// <param name="record">The record to convert. Its time is treated as UTC if its
	///   <see cref="DateTime.Kind"/> is <see cref="DateTimeKind.Utc"/>, otherwise as local time in
	///   the configured time zone.</param>
	public void AdaptTimeZone(ref TimeValue record) => AdaptTimeZone(ref record, UseUniversalTime);

	#endregion Time handling

	#region Data access

	/// <inheritdoc/>
	public override IEnumerable<TimeValue> GetRange(DateTime startTime, DateTime endTime)
	{
		ThrowIfDisposed();

		// Stop if the file is still empty
		if (StartTime == DateTime.MinValue)
			yield break;

		AdaptTimeZone(ref startTime, UseUniversalTime);
		AdaptTimeZone(ref endTime, UseUniversalTime);

		// StartTime is off the grid when the length is no multiple of the interval
		if (startTime < StartTime)
			startTime = StartTime;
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

	/// <inheritdoc/>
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

	/// <inheritdoc/>
	public override IEnumerable<TimeValue> GetFirst(DateTime fromTime, int count)
	{
		ThrowIfDisposed();

		if (count <= 0)
			yield break;
		if (EndTime == DateTime.MinValue)
			yield break;

		AdaptTimeZone(ref fromTime, UseUniversalTime);

		// StartTime is off the grid when the length is no multiple of the interval
		if (fromTime < StartTime)
			fromTime = StartTime;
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
