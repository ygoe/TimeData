using Unclassified.TimeData.Storage;

namespace Unclassified.TimeData.Aggregations;

/// <summary>
/// Base class for interval aggregators that carry the last value of an interval forward into the
/// following intervals, until an interval has a record of its own at its start.
/// </summary>
/// <remarks>
/// When the last record of an interval changes, the intervals it is carried into are recomputed
/// by <see cref="UpdateFollowingIntervals"/> through <see cref="RecomputeInterval"/>. A derived
/// aggregator implements that with the same computation as its <see cref="IntervalAggregator.Start"/>,
/// so that a live correction gives the same result as <see cref="Aggregator.Recalculate"/>.
/// </remarks>
public abstract class CarryForwardAggregator : IntervalAggregator
{
	/// <summary>
	/// Initializes a new instance of the <see cref="CarryForwardAggregator"/> class.
	/// </summary>
	/// <param name="source">The source time series the aggregated values are calculated from.</param>
	/// <param name="destination">The destination time series the aggregated values are written
	///   to.</param>
	protected CarryForwardAggregator(TimeSeries source, FixedTimeSeries destination)
		: base(source, destination)
	{
	}

	/// <inheritdoc/>
	/// <remarks>
	/// A completed interval without its own records gets the carried value.
	/// </remarks>
	protected sealed override bool FillsEmptyIntervals => true;

	/// <summary>
	/// Computes the result of an interval after the current one and writes it to the destination.
	/// </summary>
	/// <param name="records">The source records of the interval in ascending time order, prepended
	///   with the record carried into it. Never empty.</param>
	/// <param name="intervalStartUtc">The start time of the interval, in UTC.</param>
	/// <param name="intervalEndUtc">The end time of the interval, in UTC.</param>
	/// <param name="hasLaterRecord"><see langword="true"/> if the source has a record after the
	///   interval, so the interval is complete.</param>
	/// <remarks>
	/// The records have the same shape as the ones <see cref="IntervalAggregator.Start"/> reads with
	/// <see cref="IntervalAggregator.GetRecords"/>, so the implementation must compute them the same
	/// way, without changing the aggregator state.
	/// </remarks>
	protected abstract void RecomputeInterval(
		List<TimeValue> records,
		DateTime intervalStartUtc,
		DateTime intervalEndUtc,
		bool hasLaterRecord);

	/// <summary>
	/// Recomputes the intervals after the current one that the last record in or before the
	/// current interval is carried into.
	/// </summary>
	/// <param name="record">The record that was just processed by <see cref="IntervalAggregator.Start"/>
	///   or <see cref="IntervalAggregator.Update"/>, with UTC time.</param>
	/// <param name="lastRecord">The last record in or before the current interval after
	///   <paramref name="record"/> was processed, or <see cref="TimeValue.Empty"/> if there is
	///   none.</param>
	/// <remarks>
	/// Does nothing unless <paramref name="record"/> is, or for a deletion was, the last record of
	/// the current interval and the source has later intervals. The walk ends at the first interval
	/// with records of its own, because that interval's last record is carried on instead.
	/// </remarks>
	protected void UpdateFollowingIntervals(TimeValue record, TimeValue lastRecord)
	{
		if (!IsLastRecordOfInterval(record) || LastSourceRecordTime < IntervalEndUtc)
			return;

		var intervalStart = IntervalEnd;
		while (true)
		{
			var intervalEnd = intervalStart + destination.Config.Interval;
			var intervalStartUtc = intervalStart;
			destination.AdaptTimeZone(ref intervalStartUtc, useUniversalTime: true);
			var intervalEndUtc = intervalEnd;
			destination.AdaptTimeZone(ref intervalEndUtc, useUniversalTime: true);
			var records = source.GetRange(intervalStartUtc, intervalEndUtc.AddTicks(-1)).ToList();
			bool nextRecordExists = source.GetFirst(intervalEndUtc, 1).Any();
			if (records.Count == 0 && !nextRecordExists)
			{
				// The source has no record in or after this interval, so the following
				// interval with own values that LastSourceRecordTime promised does not
				// exist: the reads above see the final storage state, while that time only
				// reflects the record events processed so far and stays ahead when later
				// records were deleted in a batch whose deletion events are still queued.
				// Walking on would never find such an interval.
				break;
			}
			if (records.Count > 0 && records[0].Time == intervalStartUtc)
			{
				// A record at the interval start replaces the carried value
				break;
			}

			if (lastRecord.IsEmpty && records.Count == 0)
			{
				// No own values and no value before the interval
				DeleteDestinationRecord(intervalStartUtc);
			}
			else
			{
				List<TimeValue> intervalRecords = lastRecord.IsEmpty ? records : [lastRecord, .. records];
				Log($"UpdateFollowingIntervals: {intervalStartUtc:s} -> RecomputeInterval");
				RecomputeInterval(intervalRecords, intervalStartUtc, intervalEndUtc, nextRecordExists);
			}
			if (records.Count > 0)
			{
				// Stop after the first interval that has its own values again, our influence ends
				// there
				break;
			}
			intervalStart = intervalEnd;
		}
	}
}
