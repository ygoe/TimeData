using Unclassified.TimeData.Storage;

namespace Unclassified.TimeData.Aggregations;

/// <summary>
/// Implements a moving aggregator that calculates the minimum value over the trailing window, as
/// the minimum of the source slots' minimums (or values, if the source carries no min/max range).
/// </summary>
/// <remarks>
/// The still-open provisional source slot is included, so a new low is reflected immediately
/// without waiting for the slot to complete.
/// </remarks>
public class MovingMinimumAggregator : MovingAggregator
{
	/// <inheritdoc/>
	public MovingMinimumAggregator(FixedTimeSeries source, FixedTimeSeries destination, Duration window)
		: base(source, destination, window)
	{
	}

	/// <inheritdoc/>
	protected override bool IncludeProvisionalSlot => true;

	/// <inheritdoc/>
	protected override bool TryReduce(IReadOnlyList<TimeValue> slots, out double value, out double minValue, out double maxValue, out bool hasMinMax)
	{
		double min = double.PositiveInfinity;
		foreach (var slot in slots)
		{
			double slotMin = source.Config.HasMinMaxValues ? slot.MinValue : slot.Value;
			if (slotMin < min)
				min = slotMin;
		}
		value = min;
		minValue = 0;
		maxValue = 0;
		hasMinMax = false;
		return !double.IsInfinity(min);
	}
}
