namespace Unclassified.TimeData.Storage;

/// <summary>
/// The base class of all time series, which store records of type <see cref="TimeValue"/> and
/// provide read and write access to them.
/// </summary>
/// <remarks>
/// <para>
/// A <see cref="FixedTimeSeries"/> stores at most one record per slot of a fixed, aligned time
/// grid, a <see cref="FlexibleTimeSeries"/> stores records at arbitrary times. Each has a file
/// and an in-memory implementation. All of them accept a record time either in UTC
/// (<see cref="DateTimeKind.Utc"/>) or in the local time of the configured
/// <see cref="TimeSeriesConfig.TimeZone"/> (any other kind), and the read methods return times in
/// UTC.
/// </para>
/// <para>
/// A record is deleted by writing <see cref="TimeValue.EmptyFor(DateTime)"/> at its time with
/// <see cref="AddOrUpdate"/>. Every change, including a deletion, raises <see cref="RecordAdded"/>,
/// which is how aggregators and calculations learn of new source data.
/// </para>
/// <para>
/// <b>Thread safety:</b> all members are safe to call concurrently from any threads. Reads and
/// writes may overlap freely; a read observes either the state before or after a concurrent write,
/// never a torn record.
/// </para>
/// <para>
/// <see cref="RecordAdded"/>, <see cref="BufferedRecordsStart"/> and
/// <see cref="BufferedRecordsEnd"/> handlers run synchronously on the thread that caused the
/// notification and <b>outside</b> the series' locks, so a handler may write on into downstream
/// series without deadlocking. Writing back into a series that is still propagating a record on the
/// same call chain is a cycle and throws <see cref="CyclicSeriesDependencyException"/> rather than
/// recursing without bound. The flip side of unlocked handlers is that two handler invocations can
/// run concurrently on different threads; a handler that keeps state must synchronize itself.
/// Handlers must not assume they run in a particular order relative to handlers of other series.
/// </para>
/// <para>
/// Construction, <see cref="ChangeLength"/>, <see cref="Delete"/> and <see cref="Dispose()"/> are
/// the exception: the caller must ensure no other operation on the same instance is in flight.
/// </para>
/// </remarks>
public abstract class TimeSeries : IDisposable
{
	#region Constructors

	/// <summary>
	/// Initializes a new instance of the <see cref="TimeSeries"/> class.
	/// </summary>
	/// <param name="directory">The directory the series is stored in.</param>
	/// <param name="fileNamePrefix">The file name prefix of the series.</param>
	public TimeSeries(string directory, string fileNamePrefix)
	{
		Directory = directory;
		FileNamePrefix = fileNamePrefix;
	}

	#endregion Constructors

	#region Properties

	/// <summary>
	/// Gets the directory that holds the files of the series, or <c>""</c> for an in-memory series.
	/// </summary>
	public string Directory { get; }

	/// <summary>
	/// Gets the prefix of the series' file names, or the name of an in-memory series. It also
	/// identifies the series in exception messages.
	/// </summary>
	public string FileNamePrefix { get; }

	/// <summary>
	/// Gets the configuration of the series.
	/// </summary>
	/// <remarks>
	/// For a series that opened existing files, this is the configuration read from them, which can
	/// differ from the configuration passed to the constructor (see the constructors of
	/// <see cref="FileFixedTimeSeries"/> and <see cref="FileFlexibleTimeSeries"/>).
	/// </remarks>
	public TimeSeriesConfig Config { get; protected set; } = TimeSeriesConfig.Default;

	/// <summary>
	/// Gets the earliest time that the series holds records for, or <see cref="DateTime.MinValue"/>
	/// if this is not known yet because the series is empty.
	/// </summary>
	/// <remarks>
	/// It lies <see cref="TimeSeriesConfig.Length"/> before the latest record, or for a
	/// <see cref="FileFlexibleTimeSeries"/> before the current time. A record older than this is
	/// not stored by most implementations, and aggregators ignore changes before it. The time is in
	/// the time zone that the series stores its records in, which is local time for a
	/// <see cref="FixedTimeSeries"/> whose <see cref="FixedTimeSeries.UseUniversalTime"/> is
	/// <see langword="false"/>.
	/// </remarks>
	public abstract DateTime StartTime { get; }

	#endregion Properties

	#region Events

	/// <summary>
	/// Notifies of a record that was added, updated or deleted in the time series.
	/// </summary>
	/// <remarks>
	/// <para>
	/// A deletion is raised as an empty record (<see cref="TimeValue.IsEmpty"/>) at the deleted
	/// time. A record added with <see cref="ProcessingFlags.DoNotPersist"/> is raised although it
	/// is not stored. A record that the series does not store because it is too old is not raised,
	/// and a record identical to the stored one may be skipped.
	/// </para>
	/// <para>
	/// The record's time is in the time zone that the series stores it in, which is local time
	/// (with <see cref="TimeValueFlags.Local"/>) for a <see cref="FixedTimeSeries"/> whose
	/// <see cref="FixedTimeSeries.UseUniversalTime"/> is <see langword="false"/>. Convert it with
	/// <see cref="AdaptTimeZone(ref TimeValue, bool)"/> before comparing it with UTC times.
	/// </para>
	/// <para>
	/// While <see cref="BufferRecordAddedEvent"/> is set, the event is held back and raised later.
	/// The handler runs synchronously on the writing thread, outside the series' locks (see the
	/// thread-safety notes on <see cref="TimeSeries"/>).
	/// </para>
	/// </remarks>
	public event EventHandler<TimeValue>? RecordAdded;

	/// <summary>
	/// Notifies that multiple buffered <see cref="RecordAdded"/> events will be raised and event
	/// handlers may buffer their operations as well.
	/// </summary>
	/// <remarks>
	/// Always followed by <see cref="BufferedRecordsEnd"/>, also if a handler throws. Aggregators
	/// use the pair to buffer their own destination events for the batch.
	/// </remarks>
	public event EventHandler? BufferedRecordsStart;

	/// <summary>
	/// Notifies that all buffered <see cref="RecordAdded"/> events have been raised and event
	/// handlers may finish their operation.
	/// </summary>
	public event EventHandler? BufferedRecordsEnd;

	/// <summary>
	/// Synchronizes access to the buffered records and the buffering flag.
	/// </summary>
	/// <remarks>
	/// Event handlers are invoked outside this lock. They run arbitrary code that may write back
	/// into this series, so holding the lock across them would serialize the whole downstream
	/// pipeline and expose the buffer to re-entrant modification. The flush therefore takes the
	/// buffered records and clears the buffer under the lock, then raises the events from that
	/// snapshot.
	/// </remarks>
	private readonly Lock bufferLock = new();

	private readonly List<TimeValue> bufferedRecords = [];

	/// <summary>
	/// Maps a buffered record's time to its index in <see cref="bufferedRecords"/>.
	/// </summary>
	/// <remarks>
	/// Keeps the replace-at-same-time lookup constant-time; a linear scan would make buffered
	/// batches of thousands of records quadratic. Must be cleared together with
	/// <see cref="bufferedRecords"/>.
	/// </remarks>
	private readonly Dictionary<DateTime, int> bufferedRecordIndexes = [];

	/// <summary>
	/// The series currently propagating a record on this thread, innermost last. Used to detect a
	/// series feeding back into itself through its <see cref="RecordAdded"/> subscribers.
	/// </summary>
	/// <remarks>
	/// Per-thread because a propagation runs synchronously on one thread; a cycle is a property of
	/// that single call chain. A back-edge would otherwise re-enter an aggregator's lock recursively
	/// and recurse without bound into a <see cref="StackOverflowException"/>.
	/// </remarks>
	[ThreadStatic]
	private static List<TimeSeries>? recordPropagationChain;

	/// <summary>
	/// Raises <see cref="RecordAdded"/> for a record that was written, or buffers it while
	/// <see cref="BufferRecordAddedEvent"/> is set.
	/// </summary>
	/// <param name="record">The record that was added, updated or deleted.</param>
	/// <remarks>
	/// An implementation calls this after it has left its own lock, so that a handler can write
	/// into this or another series without deadlocking.
	/// </remarks>
	/// <exception cref="CyclicSeriesDependencyException">A handler wrote back into this series
	///   while it was still propagating the record.</exception>
	protected virtual void RaiseRecordAdded(TimeValue record)
	{
		lock (bufferLock)
		{
			if (bufferRecordAddedEvent)
			{
				// Add the record to the buffer, but replace any buffered record at the same time
				// as it would overwrite its effects anyway. This reduces sending duplicate events
				// for the same record time, wasting the effects of the formerly added record.
				if (bufferedRecordIndexes.TryGetValue(record.Time, out int index))
				{
					bufferedRecords[index] = record;
				}
				else
				{
					bufferedRecordIndexes[record.Time] = bufferedRecords.Count;
					bufferedRecords.Add(record);
				}
				return;
			}
		}

		using (new RecordPropagationScope(this))
		{
			RecordAdded?.Invoke(this, record);
		}
	}

	/// <summary>
	/// Pushes the series onto the current thread's propagation chain, throwing if it is already
	/// there. Paired with <see cref="ExitRecordPropagation"/> via <see cref="RecordPropagationScope"/>.
	/// </summary>
	/// <exception cref="CyclicSeriesDependencyException">The series is already propagating a record
	///   on this call chain, i.e. it feeds back into itself.</exception>
	private void EnterRecordPropagation()
	{
		var chain = recordPropagationChain ??= new List<TimeSeries>(8);
		int existing = chain.IndexOf(this);
		if (existing >= 0)
		{
			var cycle = new List<TimeSeries>(chain.Count - existing + 1);
			for (int i = existing; i < chain.Count; i++)
				cycle.Add(chain[i]);
			cycle.Add(this);
			throw new CyclicSeriesDependencyException(cycle);
		}
		chain.Add(this);
	}

	private void ExitRecordPropagation()
	{
		// Only a successful EnterRecordPropagation adds to the chain, so the thrown path never
		// reaches here (the scope was not constructed).
		var chain = recordPropagationChain!;
		chain.RemoveAt(chain.Count - 1);
	}

	/// <summary>
	/// Scopes a synchronous record propagation of a series so a re-entrant propagation of the same
	/// series is detected as a cycle.
	/// </summary>
	private readonly ref struct RecordPropagationScope
	{
		private readonly TimeSeries series;

		public RecordPropagationScope(TimeSeries series)
		{
			this.series = series;
			series.EnterRecordPropagation();
		}

		public void Dispose() => series.ExitRecordPropagation();
	}

	private bool bufferRecordAddedEvent;

	/// <summary>
	/// Gets or sets a value indicating whether <see cref="RecordAdded"/> events are held back
	/// instead of being raised immediately. Resetting it raises the held-back events.
	/// </summary>
	/// <remarks>
	/// <para>
	/// Set it before writing many records in a row, e.g. a batch of corrections, so that the
	/// subscribed aggregators process the batch once instead of once per record. A buffered record
	/// replaces an earlier buffered record at the same time, as it would overwrite its effects
	/// anyway. When the property is reset, a single held-back record is raised alone, and several
	/// are raised in the order they were written, enclosed by
	/// <see cref="BufferedRecordsStart"/> and <see cref="BufferedRecordsEnd"/>.
	/// </para>
	/// <para>
	/// The setting is a plain flag, not a counter, so buffering cannot be nested: whoever resets it
	/// first raises all held-back events. Aggregators set it on their destination themselves while
	/// they write, and while their source raises a buffered batch.
	/// </para>
	/// </remarks>
	public bool BufferRecordAddedEvent
	{
		get
		{
			lock (bufferLock)
			{
				return bufferRecordAddedEvent;
			}
		}
		set
		{
			int flushedCount;
			var singleRecord = TimeValue.Empty;
			TimeValue[]? flushedRecords = null;
			lock (bufferLock)
			{
				if (value == bufferRecordAddedEvent)
					return;
				bufferRecordAddedEvent = value;
				if (value)
					return;

				// Take the buffer contents and reset it before leaving the lock, so the events are
				// raised from a snapshot that no other thread can still modify
				flushedCount = bufferedRecords.Count;
				if (flushedCount == 1)
					singleRecord = bufferedRecords[0];
				else if (flushedCount > 1)
					flushedRecords = [.. bufferedRecords];
				bufferedRecords.Clear();
				bufferedRecordIndexes.Clear();
			}

			if (flushedCount == 1)
			{
				using (new RecordPropagationScope(this))
				{
					RecordAdded?.Invoke(this, singleRecord);
				}
			}
			else if (flushedCount > 1)
			{
				using var scope = new RecordPropagationScope(this);
				try
				{
					BufferedRecordsStart?.Invoke(this, EventArgs.Empty);
					foreach (var record in flushedRecords!)
					{
						RecordAdded?.Invoke(this, record);
					}
				}
				finally
				{
					BufferedRecordsEnd?.Invoke(this, EventArgs.Empty);
				}
			}
		}
	}

	#endregion Events

	#region Dependency graph

	/// <summary>
	/// Guards the downstream-edge graph across all series. Static because a reachability check
	/// traverses several series at once. Taken only while wiring aggregators and calculations up or
	/// down, never during record propagation, so it adds no cost to reads or writes.
	/// </summary>
	private static readonly Lock graphLock = new();

	/// <summary>
	/// The series this one feeds, i.e. the destinations of aggregators and calculations that read
	/// this series, each with the number of processors forming that edge.
	/// </summary>
	private readonly Dictionary<TimeSeries, int> downstreamSeries = [];

	/// <summary>
	/// Registers a data-flow edge from this series to <paramref name="destination"/> for a
	/// processor that reads this series and writes <paramref name="destination"/>, rejecting it if
	/// it would close a dependency cycle.
	/// </summary>
	/// <exception cref="CyclicSeriesDependencyException">The edge would make this series depend,
	///   directly or transitively, on itself.</exception>
	/// <remarks>
	/// Called when an aggregator or calculation goes live, before it propagates any record, so a
	/// cyclic wiring is refused at the moment it is created instead of deadlocking or overflowing
	/// the stack once data flows. Paired with <see cref="DisconnectDownstream"/> on teardown.
	/// </remarks>
	internal void ConnectDownstream(TimeSeries destination)
	{
		lock (graphLock)
		{
			// Adding this -> destination closes a cycle exactly when destination already reaches
			// this series through existing edges
			var pathToSelf = destination.FindDownstreamPath(this);
			if (pathToSelf != null)
			{
				var cycle = new List<TimeSeries>(pathToSelf.Count + 1) { this };
				cycle.AddRange(pathToSelf);
				throw new CyclicSeriesDependencyException(cycle);
			}
			downstreamSeries.TryGetValue(destination, out int count);
			downstreamSeries[destination] = count + 1;
		}
	}

	/// <summary>
	/// Removes one data-flow edge from this series to <paramref name="destination"/> that was
	/// registered by <see cref="ConnectDownstream"/>.
	/// </summary>
	internal void DisconnectDownstream(TimeSeries destination)
	{
		lock (graphLock)
		{
			if (downstreamSeries.TryGetValue(destination, out int count))
			{
				if (count <= 1)
					downstreamSeries.Remove(destination);
				else
					downstreamSeries[destination] = count - 1;
			}
		}
	}

	/// <summary>
	/// Returns a downstream path from this series to <paramref name="target"/>, or
	/// <see langword="null"/> if none exists. The caller must hold <see cref="graphLock"/>.
	/// </summary>
	private List<TimeSeries>? FindDownstreamPath(TimeSeries target)
	{
		// path is actually a stack, but Stack<T>.ToArray() returns everything backwards,
		// so List<T> is easier to use here
		var path = new List<TimeSeries>();
		var visited = new HashSet<TimeSeries>();
		return Visit(this) ? path : null;

		bool Visit(TimeSeries node)
		{
			path.Add(node);
			if (node == target)
				return true;
			if (visited.Add(node))
			{
				foreach (var next in node.downstreamSeries.Keys)
				{
					if (Visit(next))
						return true;
				}
			}
			path.RemoveAt(path.Count - 1);
			return false;
		}
	}

	#endregion Dependency graph

	#region Data access

	/// <summary>
	/// Adds or updates a record in the series.
	/// </summary>
	/// <param name="record">The record to add. Any existing record with the same time will be
	///   overwritten. Its time is interpreted as universal time (UTC) if its
	///   <see cref="DateTime.Kind"/> is <see cref="DateTimeKind.Utc"/>, otherwise as local time
	///   subject to the time zone configured for the series.</param>
	/// <param name="processingFlags">Flags that control how the operation is processed, separate from
	///   the record's own quality flags. <see cref="ProcessingFlags.DoNotPersist"/> validates the
	///   record and raises <see cref="RecordAdded"/> (participating in buffering) but does not write
	///   it to storage.</param>
	/// <remarks>
	/// <para>
	/// To delete a record at a specific time, pass a record created with
	/// <see cref="TimeValue.EmptyFor(DateTime)"/>. There is no separate "Delete" method for records
	/// because technically, records can only be updated in a fixed time series, or added in a
	/// flexible time series (only the last record in a file can be updated if it has the same time).
	/// </para>
	/// <para>
	/// A file series keeps written data in its page cache until <see cref="Flush"/> or
	/// <see cref="Dispose()"/> is called, or the cache needs the page for other data.
	/// </para>
	/// </remarks>
	/// <exception cref="InvalidOperationException">The record's value, minimum or maximum is NaN or
	///   infinite, or a Missing-rated record is also marked implausible or incomplete (see
	///   <see cref="TimeValue.Validate"/>).</exception>
	/// <exception cref="ArgumentException">The record has no time, or for a
	///   <see cref="FixedTimeSeries"/>, its time is not aligned to the interval.</exception>
	/// <exception cref="ObjectDisposedException">The series has been disposed.</exception>
	public abstract void AddOrUpdate(TimeValue record, ProcessingFlags processingFlags = ProcessingFlags.None);

	/// <summary>
	/// Gets a record at the specified time.
	/// </summary>
	/// <param name="time">The time of the record to retrieve. The time will be interpreted as
	///   universal time (UTC) if its <see cref="DateTime.Kind"/> is <see cref="DateTimeKind.Utc"/>,
	///   otherwise it will be interpreted as local time subject to the time zone configured for the
	///   series.</param>
	/// <returns>The record at the specified time. If no record was found, the
	///   <see cref="TimeValue.Empty"/> record is returned. The returned record's time is always in
	///   universal time (UTC), regardless of how the series stores it internally.</returns>
	/// <remarks>
	/// Only a record at exactly this time is found. To get the value that was valid at a time, use
	/// <see cref="GetLatest"/> with a count of 1.
	/// </remarks>
	public abstract TimeValue Get(DateTime time);

	/// <summary>
	/// Gets all non-empty records in the specified time range, ordered by time.
	/// </summary>
	/// <param name="startTime">The start time of the range to retrieve. The time will be
	///   interpreted as universal time (UTC) if its <see cref="DateTime.Kind"/> is
	///   <see cref="DateTimeKind.Utc"/>, otherwise it will be interpreted as local time subject to
	///   the time zone configured for the series.</param>
	/// <param name="endTime">The end time of the range to retrieve. A record at exactly this time
	///   is included in the result. The time will be interpreted as universal time (UTC) if its
	///   <see cref="DateTime.Kind"/> is <see cref="DateTimeKind.Utc"/>, otherwise it will be
	///   interpreted as local time subject to the time zone configured for the series.</param>
	/// <returns>The records in the specified time range, ordered by time. If no records were found,
	///   the sequence is empty. Returned records carry their times in universal time (UTC),
	///   regardless of how the series stores them internally.</returns>
	/// <remarks>
	/// The sequence may be read lazily while it is enumerated. To write into the same series while
	/// going through the records, materialize it first, e.g. with <c>ToList()</c>.
	/// <see cref="DateTime.MinValue"/> and <see cref="DateTime.MaxValue"/> can be passed to read
	/// everything.
	/// </remarks>
	public abstract IEnumerable<TimeValue> GetRange(DateTime startTime, DateTime endTime);

	/// <summary>
	/// Gets the latest <paramref name="count"/> records up to (including) the specified time.
	/// </summary>
	/// <param name="upToTime">The last time of records to retrieve. The time will be interpreted as
	///   universal time (UTC) if its <see cref="DateTime.Kind"/> is <see cref="DateTimeKind.Utc"/>,
	///   otherwise it will be interpreted as local time subject to the time zone configured for the
	///   series.</param>
	/// <param name="count">The maximum number of records to retrieve.</param>
	/// <returns>The records up to the specified time, ordered by time. If no records were found,
	///   the sequence is empty. Returned records carry their times in universal time (UTC),
	///   regardless of how the series stores them internally.</returns>
	/// <remarks>
	/// <c>GetLatest(DateTime.MaxValue, 1)</c> gets the latest record of the series, and
	/// <c>GetLatest(time, 1)</c> the record that was valid at <c>time</c>. The sequence may be read
	/// lazily, like that of <see cref="GetRange"/>.
	/// </remarks>
	public abstract IEnumerable<TimeValue> GetLatest(DateTime upToTime, int count);

	/// <summary>
	/// Gets the first <paramref name="count"/> records from (including) the specified time on.
	/// </summary>
	/// <param name="fromTime">The first time of records to retrieve. The time will be interpreted
	///   as universal time (UTC) if its <see cref="DateTime.Kind"/> is
	///   <see cref="DateTimeKind.Utc"/>, otherwise it will be interpreted as local time subject to
	///   the time zone configured for the series.</param>
	/// <param name="count">The maximum number of records to retrieve.</param>
	/// <returns>The records from the specified time on, ordered by time. If no records were found,
	///   the sequence is empty. Returned records carry their times in universal time (UTC),
	///   regardless of how the series stores them internally.</returns>
	/// <remarks>
	/// <c>GetFirst(DateTime.MinValue, 1)</c> gets the earliest record of the series. The sequence
	/// may be read lazily, like that of <see cref="GetRange"/>.
	/// </remarks>
	public abstract IEnumerable<TimeValue> GetFirst(DateTime fromTime, int count);

	/// <summary>
	/// Writes all buffered changes to the storage files.
	/// </summary>
	/// <remarks>
	/// Writes are collected in a page cache to save write operations on the storage device. The
	/// host decides how much data it can afford to lose in a power failure and calls this method
	/// accordingly, e.g. once per minute or after each completed aggregation interval.
	/// <see cref="Dispose()"/> also flushes. An in-memory series has nothing to write.
	/// </remarks>
	public abstract void Flush();

	/// <summary>
	/// Sets the configuration to a new length. The file will be rewritten accordingly if necessary.
	/// </summary>
	/// <param name="newLength">The new length value.</param>
	/// <exception cref="ArgumentException">The new length is invalid for the series'
	///   configuration (see <see cref="TimeSeriesConfig.Validate"/>).</exception>
	/// <remarks>
	/// A fixed series copies its records into a file of the new size, keeping as many of the latest
	/// records as fit. A flexible series only changes the configuration; the files beyond the new
	/// length are deleted by the next <see cref="FileFlexibleTimeSeries.PurgeFiles"/>.
	/// </remarks>
	public abstract void ChangeLength(Duration newLength);

	/// <summary>
	/// Deletes the files of the time series, or all records of an in-memory series.
	/// </summary>
	/// <remarks>
	/// The files of a file series must be closed before, e.g. by calling <see cref="Dispose()"/>.
	/// </remarks>
	public abstract void Delete();

	/// <summary>
	/// Unloads all file cache pages that haven't been used since the last call of this method to
	/// free unused memory. This method may be called from time to time, possibly depending on the
	/// total used cache pages (from <see cref="UsedCachePages"/>) of all time series instances.
	/// </summary>
	public abstract void ReleaseUnusedCachePages();

	/// <summary>
	/// Gets the number of file cache pages currently allocated for the time series.
	/// </summary>
	/// <remarks>
	/// A page is 4096 bytes large which is the buffer size of a <see cref="FileStream"/>.
	/// The value is defined in <see cref="TimeSeriesFile.PageSize"/>.
	/// </remarks>
	public abstract int UsedCachePages { get; }

	#endregion Data access

	#region Time handling

	/// <summary>
	/// Converts a time to universal time or to local time in the configured
	/// <see cref="TimeSeriesConfig.TimeZone"/>, if it is not in that form already.
	/// </summary>
	/// <param name="time">The time to convert. It is treated as UTC if its
	///   <see cref="DateTime.Kind"/> is <see cref="DateTimeKind.Utc"/>, otherwise as local time in
	///   the configured time zone.</param>
	/// <param name="useUniversalTime"><see langword="true"/> to convert to UTC;
	///   <see langword="false"/> to convert to local time.</param>
	/// <remarks>
	/// A local time that a change to daylight saving time skips is converted at the first valid
	/// local time after it.
	/// </remarks>
	public void AdaptTimeZone(ref DateTime time, bool useUniversalTime)
	{
		if (time.Kind != DateTimeKind.Utc && useUniversalTime)
			time = ConvertToUtc(time, Config.TimeZone);
		if (time.Kind == DateTimeKind.Utc && !useUniversalTime)
			time = ConvertToLocal(time, Config.TimeZone);
	}

	/// <summary>
	/// Converts the time of a record to universal time or to local time in the configured
	/// <see cref="TimeSeriesConfig.TimeZone"/>, if it is not in that form already.
	/// </summary>
	/// <param name="record">The record to convert. Its time is treated as described for
	///   <see cref="AdaptTimeZone(ref DateTime, bool)"/>.</param>
	/// <param name="useUniversalTime"><see langword="true"/> to convert to UTC;
	///   <see langword="false"/> to convert to local time.</param>
	public void AdaptTimeZone(ref TimeValue record, bool useUniversalTime)
	{
		if (record.Time.Kind != DateTimeKind.Utc && useUniversalTime)
			record = record.ToUniversalTime(Config.TimeZone);
		if (record.Time.Kind == DateTimeKind.Utc && !useUniversalTime)
			record = record.ToLocalTime(Config.TimeZone);
	}

	private static DateTime ConvertToUtc(DateTime time, TimeZoneInfo timeZone) =>
		TimeZoneConversion.ToUniversalTime(time, timeZone);

	private static DateTime ConvertToLocal(DateTime time, TimeZoneInfo timeZone)
	{
		// Local is only allowed with the Local time zone, Unspecified is also for all other time zones
		if (time.Kind == DateTimeKind.Local)
			time = DateTime.SpecifyKind(time, DateTimeKind.Unspecified);
		return TimeZoneConversion.ToLocalTime(time, timeZone);
	}

	#endregion Time handling

	#region IDisposable pattern

	/// <summary>
	/// Gets a value indicating whether the series has been disposed.
	/// </summary>
	public bool IsDisposed { get; private set; }

	/// <summary>
	/// Flushes and closes the files of a file series and releases the resources of the series.
	/// </summary>
	/// <remarks>
	/// Dispose the aggregators and calculations that use the series first, so that none of them
	/// writes into it afterwards. The data access members throw an
	/// <see cref="ObjectDisposedException"/> afterwards.
	/// </remarks>
	public void Dispose()
	{
		Dispose(disposing: true);
		GC.SuppressFinalize(this);
	}

	/// <summary>
	/// Releases the resources of the series. Derived classes close their files here and then call
	/// the base implementation.
	/// </summary>
	/// <param name="disposing"><see langword="true"/> when called from <see cref="Dispose()"/>;
	///   <see langword="false"/> when called from a finalizer.</param>
	protected virtual void Dispose(bool disposing)
	{
		if (!IsDisposed)
		{
			if (disposing)
			{
				// In derived classes: Clean up managed objects
			}
			// In derived classes: Set large fields to null
			IsDisposed = true;
		}
	}

	/// <summary>
	/// Throws an <see cref="ObjectDisposedException"/> if the series has been disposed.
	/// </summary>
	protected void ThrowIfDisposed()
	{
		ObjectDisposedException.ThrowIf(IsDisposed, this);
	}

	#endregion IDisposable pattern
}
