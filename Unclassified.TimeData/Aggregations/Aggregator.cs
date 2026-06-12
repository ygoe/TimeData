using System.Diagnostics;
using Unclassified.TimeData.Storage;

namespace Unclassified.TimeData.Aggregations;

/// <summary>
/// Base class for aggregators that calculate aggregated values from a source time series and write
/// them to a destination time series. The base class handles the common logic of managing the
/// aggregation intervals, tracking the last seen source record time, and responding to new source
/// records. The implementation of the actual aggregation logic is left to derived classes by
/// implementing the <see cref="Start"/>, <see cref="Update"/>, and <see cref="Finish"/> methods.
/// </summary>
public abstract class Aggregator : IDisposable
{
	private readonly Lock locker = new();

	/// <summary>
	/// The source time series the aggregated values are calculated from.
	/// </summary>
	protected readonly TimeSeries source;

	/// <summary>
	/// The destination time series the aggregated values are written to.
	/// </summary>
	protected readonly FixedTimeSeries destination;

	/// <summary>
	/// Indicates whether <see cref="Initialize"/> has completed. Set to <see langword="true"/> at
	/// the end of <see cref="Initialize"/>.
	/// </summary>
	protected bool isInitialized;

	private bool destinationBufferedOverride;

	/// <summary>
	/// Initializes a new instance of the <see cref="Aggregator"/> class.
	/// </summary>
	/// <param name="source">The source time series the aggregated values are calculated from.</param>
	/// <param name="destination">The destination time series the aggregated values are written
	///   to.</param>
	protected Aggregator(TimeSeries source, FixedTimeSeries destination)
	{
		this.source = source;
		this.destination = destination;
	}

	/// <summary>
	/// Initializes the aggregator and subscribes to the source series events to process new records
	/// as they arrive. This must be called once before the aggregator goes live.
	/// </summary>
	/// <remarks>
	/// If the destination series is empty, all currently available source data (as far back as the
	/// destination's configured length) is replayed into the aggregation to back-fill an
	/// aggregation created after source data already exists. If the destination is not empty, the
	/// interval state is re-seeded from the last source record so that a still-open interval
	/// continues seamlessly after an application restart. Existing destination records are kept
	/// as-is, including the completed carry-forward fill beyond the last source record; nothing is
	/// trimmed here (changing the source while aggregators are disconnected is unsupported, use
	/// <see cref="Recalculate"/> to repair).
	/// </remarks>
	public void Initialize()
	{
		bool destIsEmpty = !destination.GetLatest(DateTime.MaxValue, 1).Any();
		if (destIsEmpty)
		{
			// The destination time series is empty, load all existing source data into the
			// aggregation. This allows creating an aggregation after source data has already been
			// collected, but of course only as far back as the source data is still available.
			foreach (var record in source.GetRange(DateTime.UtcNow - destination.Config.Length, DateTime.MaxValue).ToList())
			{
				Add(record);
			}
		}

		var lastRecord = UpdateLastSourceRecordTime(TimeValue.Empty);

		source.BufferedRecordsStart += OnSourceBufferedRecordsStart;
		source.BufferedRecordsEnd += OnSourceBufferedRecordsEnd;
		source.RecordAdded += OnSourceRecordAdded;

		if (LastSourceRecordTime != default)
		{
			// An existing record was found. Restart the state from that interval to seamlessly
			// continue after a restart of the application.
			// (See the Add method below for further comments on this check.)
			var sourceStartTime = source.StartTime;
			source.AdaptTimeZone(ref sourceStartTime, useUniversalTime: true);
			if (lastRecord.Time >= destination.Config.Interval.Ceiling(sourceStartTime))
			{
				SetIntervalFromTime(lastRecord.Time);
				Start(lastRecord);
			}
		}

		isInitialized = true;
	}

	/// <summary>
	/// Unsubscribes from the source series events and releases the resources used by the aggregator.
	/// </summary>
	public void Dispose()
	{
		source.RecordAdded -= OnSourceRecordAdded;
		source.BufferedRecordsStart -= OnSourceBufferedRecordsStart;
		source.BufferedRecordsEnd -= OnSourceBufferedRecordsEnd;
		GC.SuppressFinalize(this);
	}

	private void OnSourceBufferedRecordsStart(object? sender, EventArgs args)
	{
		destination.BufferRecordAddedEvent = true;
		destinationBufferedOverride = true;
	}

	private void OnSourceBufferedRecordsEnd(object? sender, EventArgs args)
	{
		destination.BufferRecordAddedEvent = false;
		destinationBufferedOverride = false;
	}

	private void OnSourceRecordAdded(object? sender, TimeValue record)
	{
		string senderName = "";
		if (sender is TimeSeries timeSeries)
			senderName = Path.GetFileName(timeSeries.Directory) + "/" + timeSeries.FileNamePrefix;
		Log($"OnSourceRecordAdded from {senderName}: {record} -> Add");
		Add(record);
	}

	/// <summary>
	/// Gets or sets the raw-source aggregator this aggregator is connected to, if any. A
	/// higher-level downsampling aggregator uses the connected raw-source aggregator's
	/// <see cref="LastSourceRecordTime"/> to detect that data already covers its current interval,
	/// allowing it to write a provisional value for a carry-forward-only interval instead of
	/// leaving it empty.
	/// </summary>
	public Aggregator? RawSourceAggregator { get; set; }

	/// <summary>
	/// Gets or sets a value indicating whether this aggregator is the raw-source aggregator, i.e.
	/// the one aggregating directly from the raw source series. Such an aggregator is used as the
	/// <see cref="RawSourceAggregator"/> of higher-level downsampling aggregators.
	/// </summary>
	public bool IsRawSourceAggregator { get; set; }

	/// <summary>
	/// Writes a diagnostic log message. Only compiled into DEBUG builds.
	/// </summary>
	/// <param name="message">The message to log.</param>
	[Conditional("DEBUG")]
	protected void Log(string message)
	{
		//if (destination.Config.Interval == Duration.FromMinutes(5))
		//Console.WriteLine($"{DateTime.Now:HH:mm:ss.fff} [{destination.Config.Interval}] {message}");
	}

	#region Aggregator state data

	/// <summary>
	/// Gets or sets the time of the last record that exists in the entire source series, in UTC.
	/// </summary>
	public DateTime LastSourceRecordTime { get; protected internal set; }

	/// <summary>
	/// Gets or sets the time of the last record that exists in the current interval in the source
	/// series, in UTC. This is the current time of the aggregator state.
	/// </summary>
	public DateTime LastAddRecordTime { get; protected set; }

	/// <summary>
	/// Gets the start time of the current aggregation interval, in the time zone used by the
	/// destination series.
	/// </summary>
	public DateTime IntervalStart { get; private set; }

	/// <summary>
	/// Gets the <see cref="IntervalStart"/>, in UTC.
	/// </summary>
	public DateTime IntervalStartUtc => intervalStartUtc;
	private DateTime intervalStartUtc;

	/// <summary>
	/// Gets the end time of the current aggregation interval, in the time zone used by the
	/// destination series.
	/// </summary>
	public DateTime IntervalEnd { get; private set; }

	/// <summary>
	/// Gets the <see cref="IntervalEnd"/>, in UTC.
	/// </summary>
	public DateTime IntervalEndUtc => intervalEndUtc;
	private DateTime intervalEndUtc;

	#endregion Aggregator state data

	#region Aggregator state operations

	/// <summary>
	/// Starts a new interval and updates the aggregator state from a new record within the new
	/// interval. This resets the aggregator state for a new interval.
	/// </summary>
	/// <param name="record">The new record in the new interval, with UTC time.</param>
	/// <remarks>
	/// The implementation can write one or more records to the <see cref="destination"/> series as
	/// appropriate. It must also set <see cref="LastAddRecordTime"/> to the record's time.
	/// </remarks>
	protected abstract void Start(TimeValue record);

	/// <summary>
	/// Updates the aggregator state from a new latest non-empty record within the current interval.
	/// </summary>
	/// <param name="record">The new record with a time later than the previous records, with UTC
	///   time.</param>
	/// <remarks>
	/// The implementation can write one or more records to the <see cref="destination"/> series as
	/// appropriate. It must also set <see cref="LastAddRecordTime"/> to the record's time.
	/// </remarks>
	protected abstract void Update(TimeValue record);

	/// <summary>
	/// Finishes the current interval. This is called to indicate the presence of newer data and
	/// that the interval to be finished is now complete and the whole time up to the end of the
	/// interval should be considered, not just to the last seen record.
	/// </summary>
	/// <remarks>
	/// The implementation can write one or more records to the <see cref="destination"/> series as
	/// appropriate.
	/// </remarks>
	protected abstract void Finish();

	/// <summary>
	/// Gets a value indicating whether this aggregator writes a destination record for a completed
	/// interval that has no source records of its own, by carrying the last known value forward
	/// into it. When <see langword="false"/>, intervals without their own source records produce no
	/// destination record, so <see cref="FinishInterval"/> can skip the entire gap between the last
	/// source record and the current time instead of stepping through every empty interval.
	/// </summary>
	/// <remarks>
	/// This is intentionally abstract so every aggregator has to make an explicit decision; it must
	/// not be forgotten when adding a new aggregator.
	/// </remarks>
	protected abstract bool FillsEmptyIntervals { get; }

	#endregion Aggregator state operations

	#region Public methods

	/// <summary>
	/// Finishes the current interval and updates the destination as if a new source record was
	/// added. This can be called at startup or with the beginning of a new aggregation interval to
	/// have current records in the destination series. If not called, empty intervals will be
	/// missing and only generated as the next record comes in.
	/// </summary>
	/// <param name="currentTime">The time of the interval to start. If this time is still within
	///   the current interval or earlier, this method does nothing.</param>
	public void FinishInterval(DateTime currentTime)
	{
		lock (locker)
		{
			// Make sure we can only go into the intended branch of the Add method.
			// If initialization wasn't done or the specified time is not beyond the current interval,
			// there's nothing to do for this method.
			if (IntervalStart != default && currentTime >= IntervalEndUtc)
			{
				Log($"FinishInterval: {currentTime:s} -> Add");
				Add(TimeValue.EmptyFor(currentTime), true);
			}
		}
	}

	/// <summary>
	/// Recalculates the aggregated data from a specific point in time by replaying all available
	/// source data from that interval onwards. Destination records from that interval are deleted
	/// and regenerated. The aggregator remains live-ready after completion.
	/// </summary>
	/// <param name="fromTime">The point in time from which to recalculate. The interval
	///   containing this time and all later intervals are recalculated.</param>
	public void Recalculate(DateTime fromTime)
	{
		source.RecordAdded -= OnSourceRecordAdded;
		source.BufferedRecordsStart -= OnSourceBufferedRecordsStart;
		source.BufferedRecordsEnd -= OnSourceBufferedRecordsEnd;

		try
		{
			DateTime fromTimeUtc;
			List<TimeValue> sourceRecords;
			lock (locker)
			{
				destination.AdaptTimeZone(ref fromTime);
				var intervalStartLocal = destination.Config.Interval.Floor(fromTime);
				fromTimeUtc = intervalStartLocal;
				destination.AdaptTimeZone(ref fromTimeUtc, useUniversalTime: true);

				foreach (var record in destination.GetRange(fromTimeUtc, DateTime.MaxValue).ToList())
				{
					destination.AddOrUpdate(TimeValue.EmptyFor(record.Time));
				}

				IntervalStart = default;
				IntervalEnd = default;
				intervalStartUtc = default;
				intervalEndUtc = default;
				LastAddRecordTime = default;
				LastSourceRecordTime = default;

				sourceRecords = source.GetRange(fromTimeUtc, DateTime.MaxValue).ToList();
				if (sourceRecords.Count > 0)
				{
					// Seed the interval state to the interval that ends exactly at fromTime so the
					// first replayed source record runs the same skip-fill path as live aggregation.
					// Live aggregation forward-fills empty intervals with the previous interval's last
					// value, but only while an interval is already open (the skip-fill loop in Add).
					// After the state reset above, the first replayed record would otherwise open a
					// fresh interval directly and skip that path, leaving the carry-forward intervals
					// between fromTime and the first record empty.
					// Positioning the state on the interval right before fromTime, with
					// LastSourceRecordTime at fromTime, keeps the seed interval's Finish a no-op (its
					// guard is LastSourceRecordTime < IntervalEndUtc, and both equal fromTime) so the
					// preserved earlier records stay untouched, while the first replayed record fills
					// the skipped carry-forward intervals just like live.
					SetIntervalFromTime(fromTimeUtc.AddTicks(-1));
					LastSourceRecordTime = fromTimeUtc;
				}

				destinationBufferedOverride = true;
				destination.BufferRecordAddedEvent = true;
			}

			try
			{
				foreach (var record in sourceRecords)
				{
					Add(record);
				}
			}
			finally
			{
				lock (locker)
				{
					destinationBufferedOverride = false;
					destination.BufferRecordAddedEvent = false;
				}
			}
		}
		finally
		{
			source.RecordAdded += OnSourceRecordAdded;
			source.BufferedRecordsStart += OnSourceBufferedRecordsStart;
			source.BufferedRecordsEnd += OnSourceBufferedRecordsEnd;
		}
	}

	/// <summary>
	/// Adds a new source record to the aggregation.
	/// </summary>
	/// <param name="record">The source record to aggregate.</param>
	public void Add(TimeValue record)
	{
		//Log($"Add -> Add");
		Add(record, false);
	}

	private void Add(TimeValue record, bool finishIntervalOnly)
	{
		record.Validate();
		destination.AdaptTimeZone(ref record, useUniversalTime: true);

		lock (locker)
		{
			try
			{
				// Send added record events only after all records have been written, possibly
				// overwriting previously written records
				if (!destinationBufferedOverride)
					destination.BufferRecordAddedEvent = true;

				if (IntervalStart == default)
				{
					// Start interval for record time (only happens once per runtime)
					SetIntervalFromTime(record.Time);
					Log($"Add (first): {record} -> Start");
					Start(record);
				}
				else if (record.Time >= IntervalEndUtc)
				{
					// Finish previous interval and start new interval (second-most common case)
					Finish();
					var finishedIntervalStartUtc = IntervalStartUtc;
					var prevIntervalEndUtc = IntervalEndUtc;
					SetIntervalFromTime(record.Time);
					if (IntervalStartUtc > prevIntervalEndUtc)
					{
						// We skipped one or more intervals, may need to fill those
						var targetIntervalStartUtc = IntervalStartUtc;
						SetIntervalFromTime(LastSourceRecordTime);
						if (IntervalStartUtc == finishedIntervalStartUtc)
						{
							// That interval has just been finished, don't do it again
							SetNextInterval();
						}
						if (finishIntervalOnly && !FillsEmptyIntervals)
						{
							// This aggregator writes nothing for intervals without their own source
							// records, so the entire gap between the last source record and now
							// stays empty. The last interval with data was already finalized by the
							// Finish() above, so jump straight to the target interval instead of
							// stepping through every empty interval (each of which would query the
							// source and write nothing). Avoids O(gap) startup work for such
							// aggregators over source series that no longer receive new records.
							SetIntervalFromTime(targetIntervalStartUtc);
						}
						else if (finishIntervalOnly)
						{
							// Fast path for an abandoned source whose last record is far in the
							// past: every interval between it and now is filled with the same
							// carried-forward value, and a previous run already wrote those
							// completed intervals to the destination (they survive a restart, see
							// UpdateLastSourceRecordTime). Each iteration below rebuilds its state
							// from the source independently (Start(default)), so we can resume
							// right after the latest existing destination record instead of
							// regenerating thousands of identical records. This avoids minutes of
							// startup work for source series that no longer receive new records.
							var lastDest = destination.GetLatest(DateTime.MaxValue, 1).FirstOrDefault(TimeValue.Empty);
							if (!lastDest.IsEmpty)
							{
								var lastDestStartUtc = lastDest.Time;
								destination.AdaptTimeZone(ref lastDestStartUtc, useUniversalTime: true);
								// Only ever skip forward (the destination must already cover the
								// start of the gap), and never past the target interval, because
								// the Start after the loop must open the target interval.
								if (lastDestStartUtc >= IntervalStartUtc)
								{
									SetIntervalFromTime(lastDestStartUtc);
									// Skip the latest existing record's interval only if it is
									// final and will not change. A provisional one means the
									// previous run stopped mid-interval (the interval was not
									// finished yet), so it must be reprocessed; resume at it
									// rather than after it.
									if (!lastDest.Flags.HasFlag(TimeValueFlags.Provisional))
										SetNextInterval();
									if (IntervalStartUtc > targetIntervalStartUtc)
										SetIntervalFromTime(targetIntervalStartUtc);
								}
							}
						}
						while (IntervalStartUtc < targetIntervalStartUtc)
						{
							Log($"Add (skipped): {record} -> Start");
							Start(finishIntervalOnly ? default : record);
							Finish();
							SetNextInterval();
						}
					}
					Log($"Add (skipped last): {record} -> Start");
					Start(finishIntervalOnly ? default : record);
				}
				else if (record.Time < IntervalStartUtc)
				{
					// Switch to an earlier interval and continue there, if the record is within an
					// interval that is still completely available in the source series (incomplete
					// intervals could not be processed so these old changes must be ignored)
					var sourceStartTime = source.StartTime;
					source.AdaptTimeZone(ref sourceStartTime, useUniversalTime: true);
					if (record.Time >= destination.Config.Interval.Ceiling(sourceStartTime))
					{
						SetIntervalFromTime(record.Time);
						Log($"Add (back): {record} -> Start");
						Start(record);
					}
				}
				else if (record.Time == IntervalStartUtc && record.Time > LastAddRecordTime)
				{
					// A record arrives exactly at the interval start while the interval so far
					// holds only a carried-forward value from before it (LastAddRecordTime is
					// before the interval start). It supersedes the carry-forward entirely, so
					// restart the interval cleanly: Start re-reads the source and skips the
					// carry-forward, discarding the carried value's effect on the value, min/max,
					// counts and flags.
					if (!record.IsEmpty)
					{
						Log($"Add (interval start supersede): {record} -> Start");
						Start(record);
					}
					// Ignore deletions, they would delete something that wasn't even there
				}
				else if (record.Time > LastAddRecordTime)
				{
					// Update state with new latest record within the current interval (most common case)
					if (!record.IsEmpty)
					{
						Update(record);
					}
					// Ignore deletions, they would delete something that wasn't even there
				}
				else
				{
					// Restart the current interval for records added at or before the latest record time
					Log($"Add (restart): {record} -> Start");
					Start(record);
				}
			}
			finally
			{
				if (!destinationBufferedOverride)
					destination.BufferRecordAddedEvent = false;
			}
		}
	}

	#endregion Public methods

	#region Helper methods

	private void SetIntervalFromTime(DateTime time)
	{
		destination.AdaptTimeZone(ref time);
		IntervalStart = destination.Config.Interval.Floor(time);
		SetIntervalInternal();
	}

	private void SetNextInterval()
	{
		IntervalStart = IntervalEnd;
		SetIntervalInternal();
	}

	private void SetIntervalInternal()
	{
		IntervalEnd = IntervalStart + destination.Config.Interval;

		intervalStartUtc = IntervalStart;
		intervalEndUtc = IntervalEnd;
		destination.AdaptTimeZone(ref intervalStartUtc, useUniversalTime: true);
		destination.AdaptTimeZone(ref intervalEndUtc, useUniversalTime: true);
	}

	/// <summary>
	/// Updates <see cref="LastSourceRecordTime"/> from a record and handles the deletion of the
	/// last source record. Derived aggregators must call this for every record they process so the
	/// tracked last source record time stays current.
	/// </summary>
	/// <param name="record">The record that was added or deleted. Pass <see cref="TimeValue.Empty"/>
	///   to look up the current last source record (also used during initialization).</param>
	/// <returns>The passed <paramref name="record"/>, or, if the last record was deleted (or an
	///   empty record was passed), the new last record found in the source series.</returns>
	/// <remarks>
	/// A non-empty record later than the current last record advances
	/// <see cref="LastSourceRecordTime"/>. An empty record at the current last record time means
	/// the last record was deleted: the new last record is looked up in the source series and any
	/// now orphaned destination records beyond it are deleted.
	/// </remarks>
	protected TimeValue UpdateLastSourceRecordTime(TimeValue record)
	{
		if (!record.IsEmpty && record.Time > LastSourceRecordTime)
		{
			// A new last record was found: remember its time
			LastSourceRecordTime = record.Time;
		}
		else if (record.IsEmpty && record.Time == LastSourceRecordTime)
		{
			// The last record was deleted (or initialization call): find the (new) last record. The
			// initialization call passes TimeValue.Empty (time DateTime.MinValue); an actual
			// deletion of the current last record passes that record's real time.
			bool initializationLookup = record.Time == default;
			var lastRecord = source.GetLatest(DateTime.MaxValue, 1).FirstOrDefault(TimeValue.Empty);
			LastSourceRecordTime = lastRecord.Time;

			// On an actual deletion of the current last record, the destination records after the
			// new last source record are now orphaned and must be removed.
			// The initialization lookup deletes nothing: completed destination records beyond the
			// last source record are the carry-forward fill that FinishInterval wrote for
			// already-ended intervals; they are kept so FinishInterval can resume from there (see
			// its skip-ahead) instead of regenerating the whole gap on every restart, and the
			// still-open last interval is replayed by the re-seed in Initialize anyway.
			if (!initializationLookup)
			{
				var excessRecords = destination.GetRange(LastSourceRecordTime.AddTicks(1), DateTime.MaxValue).ToList();
				foreach (var excessRecord in excessRecords)
				{
					destination.AddOrUpdate(TimeValue.EmptyFor(excessRecord.Time));
				}
			}
			record = lastRecord;
		}
		return record;
	}

	/// <summary>
	/// Gets the source records of the current interval, optionally prepended with the latest
	/// records from before the interval start to carry a value forward into the interval.
	/// </summary>
	/// <param name="withLatestBeforeInterval">The number of records right before the interval start
	///   to prepend, used to carry forward the value that was valid at the interval start. Pass 0
	///   to not include any earlier records.</param>
	/// <param name="skipIfRecordAtIntervalStart">If <see langword="true"/>, the earlier records are
	///   not prepended when a source record already exists exactly at the interval start, because
	///   the interval start is then already covered by its own record.</param>
	/// <returns>The source records within the current interval, in ascending time order, optionally
	///   prepended with the carried-forward earlier records.</returns>
	protected List<TimeValue> GetRecords(int withLatestBeforeInterval, bool skipIfRecordAtIntervalStart)
	{
		List<TimeValue> sourceRecords = [.. source.GetRange(IntervalStart, IntervalEnd.AddTicks(-1))];

		bool hasRecordAtIntervalStart = sourceRecords.Count > 0 && sourceRecords[0].Time == IntervalStartUtc;
		bool considerEarlierRecords = !(hasRecordAtIntervalStart && skipIfRecordAtIntervalStart);
		if (considerEarlierRecords && withLatestBeforeInterval > 0)
		{
			var earlierRecords = source.GetLatest(IntervalStart.AddTicks(-1), withLatestBeforeInterval);
			sourceRecords = [.. earlierRecords, .. sourceRecords];
		}
		return sourceRecords;
	}

	/// <summary>
	/// Expands the accumulated minimum and maximum values to include a source record's value range.
	/// </summary>
	/// <param name="min">The accumulated minimum, lowered if the record is smaller.</param>
	/// <param name="max">The accumulated maximum, raised if the record is larger.</param>
	/// <param name="record">The source record to include. Missing records are ignored. If the
	///   source series carries min/max values, the record's own min/max are used; otherwise its
	///   single value.</param>
	protected void UpdateMinMax(ref double min, ref double max, TimeValue record)
	{
		if (record.IsMissing)
			return;
		double recordMin = source.Config.HasMinMaxValues ? record.MinValue : record.Value;
		double recordMax = source.Config.HasMinMaxValues ? record.MaxValue : record.Value;
		if (recordMin < min) min = recordMin;
		if (recordMax > max) max = recordMax;
	}

	/// <summary>
	/// Merges a source record's flags into the accumulated interval flags.
	/// </summary>
	/// <param name="flags">The accumulated flags.</param>
	/// <param name="newFlags">The new flags to merge.</param>
	/// <param name="allRatings">Also consider the ratings <see cref="TimeValueFlags.Good"/>,
	///   <see cref="TimeValueFlags.Warning"/>, <see cref="TimeValueFlags.Error"/> when updating the
	///   flags; otherwise, only <see cref="TimeValueFlags.Missing"/> is regarded.</param>
	/// <remarks>
	/// <list type="bullet">
	/// <item>A Missing source record never raises the accumulated rating to Missing, it only sets
	///   the Incomplete flag instead.</item>
	/// <item>A higher non-missing rating(Good &lt; Warning &lt; Error) is propagated and raises the
	///   interval rating.</item>
	/// <item>Implausible, Incomplete and Provisional are OR-ed in.</item>
	/// </list>
	/// </remarks>
	protected static void UpdateFlags(ref TimeValueFlags flags, TimeValueFlags newFlags, bool allRatings = true)
	{
		var rating = flags & TimeValueFlags.RatingMask;
		bool implausible = flags.HasFlag(TimeValueFlags.Implausible);
		bool incomplete = flags.HasFlag(TimeValueFlags.Incomplete);
		bool provisional = flags.HasFlag(TimeValueFlags.Provisional);

		var newRating = newFlags & TimeValueFlags.RatingMask;
		bool newImplausible = newFlags.HasFlag(TimeValueFlags.Implausible);
		bool newIncomplete = newFlags.HasFlag(TimeValueFlags.Incomplete);
		bool newProvisional = newFlags.HasFlag(TimeValueFlags.Provisional);

		if (newRating == TimeValueFlags.Missing)
		{
			incomplete = true;
		}
		else if (newRating > rating && allRatings)
		{
			rating = newRating;
		}
		else if (rating == TimeValueFlags.Missing)
		{
			rating = newRating;
			incomplete = true;
		}

		if (newImplausible)
			implausible = true;
		if (newIncomplete)
			incomplete = true;
		if (newProvisional)
			provisional = true;

		flags = rating;
		if (flags != TimeValueFlags.Missing)
		{
			if (implausible) flags |= TimeValueFlags.Implausible;
			if (incomplete) flags |= TimeValueFlags.Incomplete;
			if (provisional) flags |= TimeValueFlags.Provisional;
		}
	}

	#endregion Helper methods
}
