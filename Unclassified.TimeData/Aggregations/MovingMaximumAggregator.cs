using Unclassified.TimeData.Storage;

namespace Unclassified.TimeData.Aggregations;

/// <summary>
/// Implements a moving aggregator that calculates the maximum value over the trailing window, as
/// the maximum of the source slots' maximums (or values, if the source carries no min/max range).
/// </summary>
/// <remarks>
/// The still-open provisional source slot is included, so a new high is reflected immediately
/// without waiting for the slot to complete.
/// </remarks>
public class MovingMaximumAggregator : MovingAggregator
{
	/// <inheritdoc/>
	public MovingMaximumAggregator(FixedTimeSeries source, FixedTimeSeries destination, Duration window)
		: base(source, destination, window)
	{
	}

	/// <inheritdoc/>
	protected override bool IncludeProvisionalSlot => true;

	/// <inheritdoc/>
	protected override bool TryReduce(IReadOnlyList<TimeValue> slots, out double value, out double minValue, out double maxValue, out bool hasMinMax)
	{
		double max = double.NegativeInfinity;
		foreach (var slot in slots)
		{
			double slotMax = source.Config.HasMinMaxValues ? slot.MaxValue : slot.Value;
			if (slotMax > max)
				max = slotMax;
		}
		value = max;
		minValue = 0;
		maxValue = 0;
		hasMinMax = false;
		return !double.IsInfinity(max);
	}
}
