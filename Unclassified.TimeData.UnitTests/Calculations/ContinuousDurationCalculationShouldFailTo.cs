using Unclassified.TimeData.Calculations;

namespace Unclassified.TimeData.UnitTests.Calculations;

/// <summary>
/// Shows how the <see cref="ContinuousDurationCalculation"/> constructor rejects invalid arguments.
/// </summary>
[TestClass]
public class ContinuousDurationCalculationShouldFailTo
{
	private static readonly CalculationInstruction instruction = (targetTime, sources) => 0;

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
