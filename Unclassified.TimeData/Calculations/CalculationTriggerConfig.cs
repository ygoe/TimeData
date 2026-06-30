using Unclassified.TimeData.Storage;

namespace Unclassified.TimeData.Calculations;

/// <summary>
/// Groups the trigger settings of a calculation, mirroring the way a <see cref="TimeSeries"/>
/// groups its settings in a <see cref="TimeSeriesConfig"/>. A calculation may use source
/// triggering, timer triggering, both, or neither (none is required, but using none yields no
/// output).
/// </summary>
public class CalculationTriggerConfig
{
	/// <summary>
	/// Gets a value indicating whether a source record triggers a result (subject to the
	/// <see cref="CoalescingDelay"/>). When <see langword="false"/> (the default value), source
	/// records do not produce results.
	/// </summary>
	public bool SourceTriggered { get; init; }

	/// <summary>
	/// Gets the quiet window that merges a burst of near-simultaneous source updates into a single
	/// computation. <see cref="TimeSpan.Zero"/> (the default value) produces a result immediately
	/// on every source record (the obvious choice when using only a single source). Only meaningful
	/// when <see cref="SourceTriggered"/> is set.
	/// </summary>
	public TimeSpan CoalescingDelay { get; init; }

	/// <summary>
	/// Gets the fixed cadence at which timer-triggered results are produced when the host calls the
	/// calculation's <see cref="Calculation.Tick"/> method. <see cref="Duration.Zero"/> (the
	/// default value) disables timer triggering. The interval is purely a description of the
	/// intended cadence (the result grid); the library runs no live timer of its own. This value
	/// will be regarded for back-fill and recalculation, though.
	/// </summary>
	public Duration TimerInterval { get; init; }

	/// <summary>
	/// Validates the trigger settings on their own, independent of any sources or destination. The
	/// durations must not be negative, and a coalescing delay is only meaningful together with
	/// source triggering. The source-dependent and destination-compatibility checks are part of
	/// each calculation kind's own validation, which composes this check with its kind-specific
	/// rules.
	/// </summary>
	/// <returns>A successful result, or a failure carrying a human-readable message.</returns>
	public CalculationValidationResult Validate()
	{
		if (CoalescingDelay < TimeSpan.Zero)
			return CalculationValidationResult.Failure("The coalescing delay must not be negative.");
		if (TimerInterval.IsAnyNegative)
			return CalculationValidationResult.Failure("The timer interval must not be negative.");
		if (CoalescingDelay > TimeSpan.Zero && !SourceTriggered)
			return CalculationValidationResult.Failure(
				"A coalescing delay is only meaningful together with source triggering.");
		return CalculationValidationResult.Success;
	}
}
