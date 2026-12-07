using Unclassified.TimeData.Calculations;

namespace Unclassified.TimeData.UnitTests.Calculations;

/// <summary>
/// Shows how <see cref="ContinuousDurationCalculation.Validate"/> and the constructor reject
/// invalid arguments.
/// </summary>
[TestClass]
public class ContinuousDurationCalculationShouldFailTo
{
	private static readonly CalculationInstruction instruction = (targetTime, sources) => 0;

	private static CalculationTriggerConfig SourceTriggered => new() { SourceTriggered = true };

	/// <summary>
	/// Checks that a negative maximum continuous downtime is reported as invalid with a message.
	/// </summary>
	[TestMethod]
	public void ValidateNegativeMaxContinuousDowntime()
	{
		using var f = new CalculationFixture();
		var source = f.Flexible("src");
		var destination = f.Flexible("dst");

		var result = ContinuousDurationCalculation.Validate(
			[source], destination, SourceTriggered, TimeSpan.FromSeconds(-1));

		Assert.IsFalse(result.IsValid);
		Assert.IsFalse(string.IsNullOrEmpty(result.Message));
	}

	/// <summary>
	/// Checks that an inconsistent trigger config makes the validation fail.
	/// </summary>
	[TestMethod]
	public void ValidateInconsistentTriggerConfig()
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

	/// <summary>
	/// Checks that the constructor throws an <see cref="ArgumentException"/> for a trigger config
	/// that fails validation.
	/// </summary>
	[TestMethod]
	public void ConstructWhenValidationFails()
	{
		using var f = new CalculationFixture();
		var source = f.Flexible("src");
		var destination = f.Flexible("dst");
		var triggers = new CalculationTriggerConfig
		{
			SourceTriggered = true,
			CoalescingDelay = TimeSpan.FromSeconds(-1),
		};

		Assert.ThrowsExactly<ArgumentException>(() =>
			new ContinuousDurationCalculation([source], destination, instruction, triggers)
			{
				MaxContinuousDowntime = TimeSpan.FromMinutes(1),
			});
	}

	/// <summary>
	/// Checks that the constructor throws an <see cref="ArgumentNullException"/> for a null
	/// instruction.
	/// </summary>
	[TestMethod]
	public void ConstructWithNullInstruction()
	{
		using var f = new CalculationFixture();
		var source = f.Flexible("src");
		var destination = f.Flexible("dst");
		var triggers = new CalculationTriggerConfig { SourceTriggered = true };

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			new ContinuousDurationCalculation([source], destination, null!, triggers)
			{
				MaxContinuousDowntime = TimeSpan.FromMinutes(1),
			});
	}
}
