using Unclassified.TimeData.Calculations;
using Unclassified.TimeData.UnitTests.Helpers;

namespace Unclassified.TimeData.UnitTests.Calculations;

/// <summary>
/// Tests for <see cref="ContinuousDurationCalculation.Validate"/> and the matching constructor
/// preconditions (calculations spec §5.2, §3.9, §5.7). A maximum continuous downtime is required
/// and must not be negative, and the kind composes the trigger config's own self-check.
/// </summary>
[TestClass]
public class ContinuousDurationCalculationValidateShould
{
	private static readonly CalculationInstruction instruction = (targetTime, sources) => 0;

	private static CalculationTriggerConfig SourceTriggered => new() { SourceTriggered = true };

	[TestMethod]
	public void AcceptFlexibleDestinationWithDowntime()
	{
		using var f = new CalculationFixture();
		var source = f.Flexible("src");
		var destination = f.Flexible("dst");

		var result = ContinuousDurationCalculation.Validate(
			[source], destination, SourceTriggered, TimeSpan.FromMinutes(1));

		Assert.IsTrue(result.IsValid);
	}

	[TestMethod]
	public void RejectNegativeMaxContinuousDowntime()
	{
		using var f = new CalculationFixture();
		var source = f.Flexible("src");
		var destination = f.Flexible("dst");

		var result = ContinuousDurationCalculation.Validate(
			[source], destination, SourceTriggered, TimeSpan.FromSeconds(-1));

		Assert.IsFalse(result.IsValid);
		Assert.IsFalse(string.IsNullOrEmpty(result.Message));
	}

	[TestMethod]
	public void ComposeTriggerConfigSelfCheck()
	{
		using var f = new CalculationFixture();
		var source = f.Flexible("src");
		var destination = f.Flexible("dst");
		var triggers = new CalculationTriggerConfig
		{
			SourceTriggered = true,
			CoalescingDelay = TimeSpan.FromSeconds(-1),
		};

		var result = ContinuousDurationCalculation.Validate(
			[source], destination, triggers, TimeSpan.FromMinutes(1));

		Assert.IsFalse(result.IsValid);
	}

	[TestMethod]
	public void ThrowFromConstructorWhenValidationFails()
	{
		using var f = new CalculationFixture();
		var source = f.Flexible("src");
		var destination = f.Flexible("dst");
		var triggers = new CalculationTriggerConfig
		{
			SourceTriggered = true,
			CoalescingDelay = TimeSpan.FromSeconds(-1),
		};

		Assert.ThrowsException<ArgumentException>(() =>
			new ContinuousDurationCalculation([source], destination, instruction, triggers)
			{
				MaxContinuousDowntime = TimeSpan.FromMinutes(1),
			});
	}

	[TestMethod]
	public void ThrowFromConstructorOnNullInstruction()
	{
		using var f = new CalculationFixture();
		var source = f.Flexible("src");
		var destination = f.Flexible("dst");

		Assert.ThrowsException<ArgumentNullException>(() =>
			new ContinuousDurationCalculation([source], destination, null!, SourceTriggered)
			{
				MaxContinuousDowntime = TimeSpan.FromMinutes(1),
			});
	}

	[TestMethod]
	public void ExposeMaxContinuousDowntime()
	{
		using var f = new CalculationFixture();
		var source = f.Flexible("src");
		var destination = f.Flexible("dst");

		var calculation = new ContinuousDurationCalculation([source], destination, instruction, SourceTriggered)
		{
			MaxContinuousDowntime = TimeSpan.FromMinutes(5),
		};

		Assert.AreEqual(TimeSpan.FromMinutes(5), calculation.MaxContinuousDowntime);
	}
}
