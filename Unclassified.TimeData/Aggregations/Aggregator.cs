using System.Diagnostics;
using Unclassified.TimeData.Storage;

namespace Unclassified.TimeData.Aggregations;

/// <summary>
/// Base class for aggregators that calculate values from a source time series and write them to a
/// destination time series. It holds the wiring shared by all aggregator families: the source and
/// destination series, subscription to the source's record events, buffered-event coordination, and
/// the value-range and flags helpers. The actual aggregation model is defined by derived classes:
/// <see cref="IntervalAggregator"/> for fixed, aligned, non-overlapping intervals, and
/// <see cref="MovingAggregator"/> for trailing sliding-window statistics.
/// </summary>
/// <remarks>
/// <para>
/// The host creates an aggregator with its source and destination series and its options, sets
/// <see cref="TimeProvider"/> if it does not use the system clock, and calls
/// <see cref="Initialize"/> once. From then on the aggregator follows every change of the source
/// through its <see cref="TimeSeries.RecordAdded"/> event. The host also drives it regularly from
/// a timer, through <see cref="IntervalAggregator.FinishInterval"/> or
/// <see cref="MovingAggregator.Tick"/>, so that results also appear while no new source records
/// arrive. <see cref="Dispose"/> detaches the aggregator from its source again.
/// </para>
/// <para>
/// An aggregator must stay attached whenever its source changes. A change made while it is not
/// attached, e.g. by another program or before <see cref="Initialize"/>, is not reflected in the
/// destination until <see cref="Recalculate"/> is called for the changed time range.
/// </para>
/// <para>
/// <b>Thread safety:</b> <see cref="Initialize"/>, <see cref="Recalculate"/> and the derived
/// aggregators' live entry points (<see cref="IntervalAggregator.Add(TimeValue)"/>,
/// <see cref="IntervalAggregator.FinishInterval"/>, <see cref="MovingAggregator.Tick"/>) are safe to
/// call concurrently; they all serialize on <see cref="locker"/>. This matters because a host
/// typically drives the live path from its data-acquisition threads and the interval completion
/// from a timer thread. Construction and <see cref="Dispose"/> must not overlap with anything else
/// on the same instance. Derived aggregators must take <see cref="locker"/> for any new public
/// entry point that touches aggregator state.
/// </para>
/// </remarks>
public abstract class Aggregator : IDisposable
{
	/// <summary>
	/// Synchronizes the state operations of derived aggregators.
	/// </summary>
	protected readonly Lock locker = new();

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

	/// <summary>
	/// Indicates that destination buffering is held open across a batch of source records, so the
	/// per-record buffering toggles in derived aggregators must not interfere.
	/// </summary>
	protected bool destinationBufferedOverride;

	/// <summary>
	/// Indicates whether the aggregator is currently subscribed to the source series events.
	/// Toggled by <see cref="SubscribeToSource"/> and <see cref="UnsubscribeFromSource"/> so
	/// <see cref="Recalculate"/> suspends and restores the subscription only when one is active.
	/// </summary>
	private bool isSubscribedToSource;

	/// <summary>
	/// Indicates whether the source-to-destination dependency edge is currently registered, so
	/// <see cref="Dispose"/> removes exactly what <see cref="ConnectSourceEdge"/> added.
	/// </summary>
	private bool sourceEdgeConnected;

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
	/// Gets or sets the clock that the aggregator reads the current time from, by default the
	/// system clock. Set it before calling <see cref="Initialize"/>, which reads it.
	/// </summary>
	public TimeProvider TimeProvider { get; set; } = TimeProvider.System;

	/// <summary>
	/// Initializes the aggregator and subscribes to the source series events to process new records
	/// as they arrive. This must be called once before the aggregator goes live.
	/// </summary>
	public abstract void Initialize();

	/// <summary>
	/// Unsubscribes from the source series events and releases the resources used by the aggregator.
	/// </summary>
	public void Dispose()
	{
		UnsubscribeFromSource();
		DisconnectSourceEdge();
		GC.SuppressFinalize(this);
	}

	/// <summary>
	/// Registers the source-to-destination dependency edge, rejecting a wiring that would make the
	/// destination feed back into the source. Derived classes call this at the start of
	/// <see cref="Initialize"/>, before any back-fill propagates a record.
	/// </summary>
	/// <exception cref="CyclicSeriesDependencyException">The wiring would form a dependency cycle.</exception>
	protected void ConnectSourceEdge()
	{
		if (sourceEdgeConnected)
			return;
		source.ConnectDownstream(destination);
		sourceEdgeConnected = true;
	}

	private void DisconnectSourceEdge()
	{
		if (sourceEdgeConnected)
		{
			source.DisconnectDownstream(destination);
			sourceEdgeConnected = false;
		}
	}

	/// <summary>
	/// Regenerates the destination data from a specific point in time onward by replaying the
	/// available source data. Destination records from that point are deleted and recomputed. While
	/// it runs, an active source subscription is suspended so live records do not interfere with
	/// the replay, and it is restored afterwards; the aggregator remains live-ready on completion.
	/// </summary>
	/// <param name="fromTime">The point in time from which to recalculate.</param>
	public void Recalculate(DateTime fromTime)
	{
		// Held across the whole replay so a concurrent FinishInterval or Tick cannot observe the
		// detached subscription or interleave with the regenerated state
		lock (locker)
		{
			bool wasSubscribed = isSubscribedToSource;
			if (wasSubscribed)
				UnsubscribeFromSource();
			try
			{
				RecalculateCore(fromTime);
			}
			finally
			{
				if (wasSubscribed)
					SubscribeToSource();
			}
		}
	}

	/// <summary>
	/// Subscribes to the source series record and buffering events.
	/// </summary>
	protected void SubscribeToSource()
	{
		source.BufferedRecordsStart += OnSourceBufferedRecordsStart;
		source.BufferedRecordsEnd += OnSourceBufferedRecordsEnd;
		source.RecordAdded += OnSourceRecordAdded;
		isSubscribedToSource = true;
	}

	/// <summary>
	/// Unsubscribes from the source series record and buffering events. Safe to call when not
	/// subscribed; removing a handler that was never added is a no-op.
	/// </summary>
	protected void UnsubscribeFromSource()
	{
		source.RecordAdded -= OnSourceRecordAdded;
		source.BufferedRecordsStart -= OnSourceBufferedRecordsStart;
		source.BufferedRecordsEnd -= OnSourceBufferedRecordsEnd;
		isSubscribedToSource = false;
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
		Log($"OnSourceRecordAdded from {senderName}: {record} -> OnSourceRecord");
		OnSourceRecord(record);
	}

	/// <summary>
	/// Handles a new record raised by the source series. Implemented by derived classes to feed
	/// their aggregation model.
	/// </summary>
	/// <param name="record">The new source record.</param>
	protected abstract void OnSourceRecord(TimeValue record);

	/// <summary>
	/// Performs the family-specific recalculation from <paramref name="fromTime"/> onward. The
	/// source subscription has already been suspended by <see cref="Recalculate"/>. Implementations
	/// delete the affected destination records and regenerate them from the source.
	/// </summary>
	/// <param name="fromTime">The point in time from which to recalculate.</param>
	protected abstract void RecalculateCore(DateTime fromTime);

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

	#region Helper methods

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
			// The first value after only missing records ends the Missing mark
			rating = allRatings ? newRating : TimeValueFlags.Unrated;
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
