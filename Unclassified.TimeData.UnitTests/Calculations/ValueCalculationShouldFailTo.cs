using Unclassified.TimeData.Calculations;

namespace Unclassified.TimeData.UnitTests.Calculations;

/// <summary>
/// Shows how the <see cref="ValueCalculation"/> constructor rejects invalid arguments.
/// </summary>
[TestClass]
public class ValueCalculationShouldFailTo
{
	private static readonly CalculationInstruction instruction = (targetTime, sources) => 0;

	[TestMethod]
	public void ConstructWhenValidationFails()
	{
		using var f = new CalculationFixture();
		var source = f.Flexible("src");
		var destination = f.Fixed("dst", Duration.Parse("PT1H"));
		var triggers = new CalculationTriggerConfig { SourceTriggered = true };

		Assert.ThrowsExactly<ArgumentException>(() =>
			new ValueCalculation([source], destination, instruction, triggers));
	}

	[TestMethod]
	public void ConstructWithNullInstruction()
	{
		using var f = new CalculationFixture();
		var source = f.Flexible("src");
		var destination = f.Flexible("dst");
		var triggers = new CalculationTriggerConfig { SourceTriggered = true };

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			new ValueCalculation([source], destination, null!, triggers));
	}
}
