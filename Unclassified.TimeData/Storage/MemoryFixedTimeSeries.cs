namespace Unclassified.TimeData.Storage;

/// <summary>
/// A time series that stores records at a fixed time grid in a volatile in-memory ring buffer.
/// It mirrors the slot mapping and window-shift behavior of <see cref="FileFixedTimeSeries"/> but
/// keeps nothing on disk, so it starts empty on every run. Intended as a short-lived, on-demand
/// regularizer feeding moving-statistics aggregators, where a persistent file would only add disk
/// writes without value.
/// </summary>
public class MemoryFixedTimeSeries : FixedTimeSeries
{
	#region Private data

	private readonly Lock locker = new();
	private readonly bool useUniversalTime;

	private TimeValue[] slots;
	private DateTime latestTime;
	private uint latestIndex = uint.MaxValue;

	#endregion Private data

	#region Constructors

	/// <summary>
	/// Initializes a new, empty instance of the <see cref="MemoryFixedTimeSeries"/> class.
	/// </summary>
	/// <param name="name">The name of the series, which is its
	///   <see cref="TimeSeries.FileNamePrefix"/> and identifies it in exception messages.</param>
	/// <param name="createConfig">The configuration of the series. The ring buffer is allocated for
	///   <see cref="FixedTimeSeries.MaxRecordCount"/> records at once, so keep the
	///   <see cref="TimeSeriesConfig.Length"/> as short as the use needs.</param>
	/// <exception cref="ArgumentException"><paramref name="createConfig"/> is invalid (see
	///   <see cref="TimeSeriesConfig.Validate"/>).</exception>
	public MemoryFixedTimeSeries(string name, TimeSeriesConfig createConfig)
		: base("", name)
	{
		createConfig.Validate(isFlexible: false);
		Config = createConfig;
		useUniversalTime = DetermineUseUniversalTime(Config);

		slots = new TimeValue[MaxRecordCount];
		Array.Fill(slots, TimeValue.Empty);
	}

	#endregion Constructors

	#region Properties

	/// <inheritdoc/>
	public override bool UseUniversalTime => useUniversalTime;

	/// <summary>
	/// Gets the earliest time that can be stored in this series.
	/// </summary>
	public override DateTime StartTime =>
		latestTime > DateTime.MinValue ? latestTime - Config.Length : DateTime.MinValue;

	/// <inheritdoc/>
	public override DateTime EndTime => latestTime;

	#endregion Properties

	#region Data access

	/// <inheritdoc/>
	public override void AddOrUpdate(TimeValue record, ProcessingFlags processingFlags = ProcessingFlags.None)
	{
		ThrowIfDisposed();
		record.Validate();
		if (record.Time == default)
			throw new ArgumentException("Cannot add or update a record without a time.");

		AdaptTimeZone(ref record, useUniversalTime);

		bool recordWritten;
		lock (locker)
		{
			ThrowIfDisposed();

			if (!Config.Interval.IsAligned(record.Time))
				throw new ArgumentException("The record time is not aligned to the file interval.");

			if (processingFlags.HasFlag(ProcessingFlags.DoNotPersist))
			{
				// Validated above, but emit without touching the ring buffer
				recordWritten = true;
			}
			else
			{
				recordWritten = WriteRecordShifting(record);
			}
		}

		if (recordWritten)
			RaiseRecordAdded(record);
	}

	/// <inheritdoc/>
	public override TimeValue Get(DateTime time)
	{
		ThrowIfDisposed();

		AdaptTimeZone(ref time, useUniversalTime);

		lock (locker)
		{
			ThrowIfDisposed();

			if (!Config.Interval.IsAligned(time))
				return TimeValue.Empty;

			long index = GetIndex(time);
			if (index == -1)
				return TimeValue.Empty;

			var record = slots[index];
			// A slot whose stored record predates the requested time is a stale ring slot that was
			// never overwritten for this window position; treat it as empty.
			if (record.IsEmpty || record.Time != time)
				return TimeValue.Empty;
			// Return the time in UTC regardless of the series' storage zone, matching
			// FileFixedTimeSeries and the read-method contract on TimeSeries.
			AdaptTimeZone(ref record, useUniversalTime: true);
			return record;
		}
	}

	/// <summary>
	/// Writes a record into the ring, shifting the window forward and erasing remapped slots as the
	/// <see cref="FileFixedTimeSeries"/> does. The caller must hold <see cref="locker"/> and pass a
	/// record whose time is adapted to the series time zone and aligned to the interval.
	/// </summary>
	/// <param name="record">The record to write.</param>
	/// <returns><see langword="true"/> if the record was written; <see langword="false"/> if its
	///   time is too old for the current window.</returns>
	private bool WriteRecordShifting(TimeValue record)
	{
		if (latestIndex == uint.MaxValue)
		{
			// The ring is empty, just start it here
			WriteToEmpty(record);
			return true;
		}
		else if (record.Time > latestTime)
		{
			// Shift the time range to the new value, erasing all new slots
			long indexIncrement = Config.Interval.CountSteps(latestTime, record.Time);
			if (indexIncrement >= MaxRecordCount)
			{
				// The new record is so far in the future that all others will be erased
				Array.Fill(slots, TimeValue.Empty);
				WriteToEmpty(record);
				return true;
			}
			else
			{
				// Set the new base time and erase all old records in the remapped slots
				while (true)
				{
					latestTime += Config.Interval;
					latestIndex = (uint)((latestIndex + 1) % MaxRecordCount);
					if (latestTime >= record.Time)
						break;
					WriteAtIndex(TimeValue.EmptyFor(latestTime));
				}
				return WriteAtIndex(record);
			}
		}
		else
		{
			// The new record is within the current time range, just write to the designated index
			// if not too old
			return WriteAtIndex(record);
		}
	}

	private void WriteToEmpty(TimeValue record)
	{
		latestIndex = 0;
		latestTime = record.Time;
		slots[0] = record;
	}

	private bool WriteAtIndex(TimeValue record)
	{
		long index = GetIndex(record.Time);
		if (index == -1)
			return false;
		slots[index] = record;
		return true;
	}

	private long GetIndex(DateTime time)
	{
		if (time == latestTime)
			return latestIndex;
		if (time > latestTime)
			return -1;
		if (time <= latestTime - Config.Length)
			return -1;

		long index = latestIndex - Config.Interval.CountSteps(time, latestTime);
		if (index < 0)
			index += MaxRecordCount;
		if (index < 0)
			throw new ArgumentOutOfRangeException(nameof(time), "The time is too old. Should not happen here.");
		return index;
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
		newConfig.Validate(isFlexible: false);

		// Snapshot before re-sizing; Get locks internally per call so this must run outside the lock
		var existing = GetRange(DateTime.MinValue, DateTime.MaxValue).ToList();
		lock (locker)
		{
			ThrowIfDisposed();

			Config = newConfig;
			ResetMaxRecordCount();
			slots = new TimeValue[MaxRecordCount];
			Array.Fill(slots, TimeValue.Empty);
			latestTime = default;
			latestIndex = uint.MaxValue;

			foreach (var record in existing)
			{
				// Records are already adapted and aligned; drop any now too old for the new length
				WriteRecordShifting(record);
			}
		}
	}

	/// <inheritdoc/>
	public override void Delete()
	{
		lock (locker)
		{
			Array.Fill(slots, TimeValue.Empty);
			latestTime = default;
			latestIndex = uint.MaxValue;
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
