using Unclassified.TimeData.Storage;

namespace Unclassified.TimeData.Aggregations;

/// <summary>
/// Implements a moving aggregator that calculates the average value over the trailing window, as
/// the equal-weight mean of the source slots (which is the time-weighted mean because the slots are
/// of equal duration). It also carries a distinct minimum/maximum range when the destination stores
/// one, taken from the source slots' ranges (or values), so detail is not lost like for
/// <see cref="AverageAggregator"/>.
/// </summary>
/// <remarks>
/// The still-open provisional source slot is excluded, because its partial coverage would distort
/// the magnitude of the mean.
/// </remarks>
public class MovingAverageAggregator : MovingAggregator
{
	/// <inheritdoc/>
	public MovingAverageAggregator(FixedTimeSeries source, FixedTimeSeries destination, Duration window)
		: base(source, destination, window)
	{
	}

	/// <inheritdoc/>
	protected override bool IncludeProvisionalSlot => false;

	/// <inheritdoc/>
	protected override bool TryReduce(IReadOnlyList<TimeValue> slots, out double value, out double minValue, out double maxValue, out bool hasMinMax)
	{
		double sum = 0;
		double min = double.PositiveInfinity;
		double max = double.NegativeInfinity;
		foreach (var slot in slots)
		{
			sum += slot.Value;
			UpdateMinMax(ref min, ref max, slot);
		}
		value = sum / slots.Count;
		hasMinMax = destination.Config.HasMinMaxValues;
		if (double.IsInfinity(min) || double.IsInfinity(max))
			min = max = value;
		minValue = min;
		maxValue = max;
		return true;
	}
}
