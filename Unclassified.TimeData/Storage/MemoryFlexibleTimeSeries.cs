namespace Unclassified.TimeData.Storage;

/// <summary>
/// A time series that stores records at arbitrary times in a volatile in-memory sorted list. It
/// mirrors the read and write behaviour of <see cref="FileFlexibleTimeSeries"/> as seen through the
/// <see cref="TimeSeries"/> members but keeps nothing on disk, so it starts empty on every run.
/// Intended for hosts and tests that need a flexible series without any file access.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="StartTime"/> counts back from the latest record instead of from the current time,
/// like in <see cref="MemoryFixedTimeSeries"/>, so the series reads no clock. Records older than
/// <see cref="StartTime"/> are dropped when a newer record moves it forward, and a record older
/// than <see cref="StartTime"/> is not stored.
/// </para>
/// <para>
/// Values are kept as given, without the precision loss of the configured
/// <see cref="TimeSeriesConfig.StorageType"/>. Minimum and maximum values are only kept with
/// <see cref="TimeSeriesConfig.HasMinMaxValues"/> and read as 0 otherwise, as from a file.
/// </para>
/// </remarks>
public class MemoryFlexibleTimeSeries : FlexibleTimeSeries
{
	#region Private data

	private readonly Lock locker = new();
	private readonly SortedList<DateTime, TimeValue> records = [];

	#endregion Private data

	#region Constructors

	/// <summary>
	/// Initializes a new, empty instance of the <see cref="MemoryFlexibleTimeSeries"/> class.
	/// </summary>
	/// <param name="name">The name of the series, which is its
	///   <see cref="TimeSeries.FileNamePrefix"/> and identifies it in exception messages.</param>
	/// <param name="createConfig">The configuration of the series. Its
	///   <see cref="TimeSeriesConfig.Length"/> limits how far back records are kept; its
	///   <see cref="TimeSeriesConfig.Interval"/> is not used.</param>
	/// <exception cref="ArgumentException"><paramref name="createConfig"/> is invalid (see
	///   <see cref="TimeSeriesConfig.Validate"/>).</exception>
	public MemoryFlexibleTimeSeries(string name, TimeSeriesConfig createConfig)
		: base("", name)
	{
		createConfig.Validate(isFlexible: true);
		Config = createConfig;
	}

	#endregion Constructors

	#region Properties

	/// <summary>
	/// Gets the earliest time that can be stored in this series, counted back from the latest
	/// record. <see cref="DateTime.MinValue"/> while the series is empty.
	/// </summary>
	public override DateTime StartTime
	{
		get
		{
			lock (locker)
			{
				return GetStartTime();
			}
		}
	}

	#endregion Properties

	#region Data access

	/// <inheritdoc/>
	public override void AddOrUpdate(TimeValue record, ProcessingFlags processingFlags = ProcessingFlags.None)
	{
		ThrowIfDisposed();
		record.Validate();
		if (record.Time == default)
			throw new ArgumentException("Cannot add or update a record without a time.");

		AdaptTimeZone(ref record, useUniversalTime: true);

		if (!processingFlags.HasFlag(ProcessingFlags.DoNotPersist))
		{
			lock (locker)
			{
				ThrowIfDisposed();

				if (!WriteRecord(record))
					return;
			}
		}

		RaiseRecordAdded(record);
	}

	/// <summary>
	/// Stores, replaces or deletes the record at its time and drops the records that a new latest
	/// record moves out of the length. The caller must hold <see cref="locker"/> and pass a record
	/// in universal time.
	/// </summary>
	/// <param name="record">The record to write.</param>
	/// <returns><see langword="true"/> if the record changed the series or deleted a record time;
	///   <see langword="false"/> if it is identical to the stored record or older than
	///   <see cref="StartTime"/>.</returns>
	private bool WriteRecord(TimeValue record)
	{
		if (record.Time < GetStartTime())
			return false;

		if (record.IsEmpty)
		{
			// Like a tombstone in a file, a delete is reported even if no record existed
			records.Remove(record.Time);
			return true;
		}

		// Kept the way a file reads it back, and compared with the new record like
		// FileFlexibleTimeSeries compares with the last record read from the file
		var storedRecord = Config.HasMinMaxValues ?
			record :
			new TimeValue(record.Time, record.Value, 0, 0, record.Flags);
		if (records.TryGetValue(record.Time, out var existingRecord) && record == existingRecord)
			return false;

		records[record.Time] = storedRecord;
		DropRecordsBeforeStartTime();
		return true;
	}

	/// <summary>
	/// Returns the earliest time that can be stored. The caller must hold <see cref="locker"/>.
	/// </summary>
	private DateTime GetStartTime() =>
		records.Count > 0 ? records.Keys[^1] - Config.Length : DateTime.MinValue;

	/// <summary>
	/// Removes the records older than <see cref="StartTime"/>. The caller must hold
	/// <see cref="locker"/>.
	/// </summary>
	private void DropRecordsBeforeStartTime()
	{
		var startTime = GetStartTime();
		while (records.Count > 0 && records.Keys[0] < startTime)
		{
			records.RemoveAt(0);
		}
	}

	/// <inheritdoc/>
	public override TimeValue Get(DateTime time)
	{
		ThrowIfDisposed();

		AdaptTimeZone(ref time, useUniversalTime: true);

		lock (locker)
		{
			ThrowIfDisposed();

			return records.TryGetValue(time, out var record) ? record : TimeValue.Empty;
		}
	}

	/// <inheritdoc/>
	public override IEnumerable<TimeValue> GetRange(DateTime startTime, DateTime endTime)
	{
		ThrowIfDisposed();

		AdaptTimeZone(ref startTime, useUniversalTime: true);
		AdaptTimeZone(ref endTime, useUniversalTime: true);

		var result = new List<TimeValue>();
		lock (locker)
		{
			ThrowIfDisposed();

			for (int index = FindFirstIndexFrom(startTime); index < records.Count; index++)
			{
				var record = records.Values[index];
				if (record.Time > endTime)
					break;
				result.Add(record);
			}
		}
		return result;
	}

	/// <inheritdoc/>
	public override IEnumerable<TimeValue> GetLatest(DateTime upToTime, int count)
	{
		ThrowIfDisposed();

		if (count <= 0)
			return [];

		AdaptTimeZone(ref upToTime, useUniversalTime: true);

		lock (locker)
		{
			ThrowIfDisposed();

			int endIndex = FindFirstIndexFrom(upToTime);
			if (endIndex < records.Count && records.Keys[endIndex] == upToTime)
				endIndex++;
			int startIndex = Math.Max(endIndex - count, 0);
			return records.Values
				.Skip(startIndex)
				.Take(endIndex - startIndex)
				.ToList();
		}
	}

	/// <inheritdoc/>
	public override IEnumerable<TimeValue> GetFirst(DateTime fromTime, int count)
	{
		ThrowIfDisposed();

		if (count <= 0)
			return [];

		AdaptTimeZone(ref fromTime, useUniversalTime: true);

		lock (locker)
		{
			ThrowIfDisposed();

			return records.Values
				.Skip(FindFirstIndexFrom(fromTime))
				.Take(count)
				.ToList();
		}
	}

	/// <summary>
	/// Returns the index of the first record at or after <paramref name="time"/>, or the record
	/// count if there is none. The caller must hold <see cref="locker"/>.
	/// </summary>
	private int FindFirstIndexFrom(DateTime time)
	{
		var keys = records.Keys;
		int startIndex = 0;
		int endIndex = keys.Count;
		while (startIndex < endIndex)
		{
			int midIndex = startIndex + (endIndex - startIndex) / 2;
			if (keys[midIndex] < time)
				startIndex = midIndex + 1;
			else
				endIndex = midIndex;
		}
		return startIndex;
	}

	/// <inheritdoc/>
	public override void Flush()
	{
		ThrowIfDisposed();
	}

	/// <inheritdoc/>
	public override void ChangeLength(Duration newLength)
	{
		ThrowIfDisposed();

		var newConfig = new TimeSeriesConfig(Config)
		{
			Length = newLength,
		};
		newConfig.Validate(isFlexible: true);

		lock (locker)
		{
			Config = newConfig;
			DropRecordsBeforeStartTime();
		}
	}

	/// <inheritdoc/>
	public override void Delete()
	{
		lock (locker)
		{
			records.Clear();
		}
	}

	/// <inheritdoc/>
	public override void ReleaseUnusedCachePages()
	{
	}

	/// <inheritdoc/>
	public override int UsedCachePages => 0;

	#endregion Data access
}
