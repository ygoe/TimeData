using Unclassified.TimeData.Storage;

namespace Unclassified.TimeData.Aggregations;

/// <summary>
/// Implements a moving aggregator that calculates the sum of the source slot values over the
/// trailing window. Pointed at a <see cref="SumAggregator"/> output it yields a moving sum; pointed
/// at a <see cref="CountAggregator"/> output it yields a moving count (both are the same reduction
/// over the slots, differing only in the source series).
/// </summary>
/// <remarks>
/// The still-open provisional source slot is excluded, because its partial coverage would distort
/// the magnitude of the sum. Source ratings other than Missing are ignored, like for the
/// <see cref="SumAggregator"/>.
/// </remarks>
public class MovingSumAggregator : MovingAggregator
{
	/// <inheritdoc/>
	public MovingSumAggregator(FixedTimeSeries source, FixedTimeSeries destination, Duration window)
		: base(source, destination, window)
	{
	}

	/// <inheritdoc/>
	protected override bool IncludeProvisionalSlot => false;

	/// <inheritdoc/>
	protected override bool PropagateRatings => false;

	/// <inheritdoc/>
	protected override bool TryReduce(IReadOnlyList<TimeValue> slots, out double value, out double minValue, out double maxValue, out bool hasMinMax)
	{
		double sum = 0;
		foreach (var slot in slots)
		{
			sum += slot.Value;
		}
		value = sum;
		minValue = 0;
		maxValue = 0;
		hasMinMax = false;
		return true;
	}
}
