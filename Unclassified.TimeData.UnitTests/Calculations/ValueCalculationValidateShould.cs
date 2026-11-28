using Unclassified.TimeData.Calculations;
using Unclassified.TimeData.Storage;

namespace Unclassified.TimeData.UnitTests.Calculations;

/// <summary>
/// Tests for <see cref="ValueCalculation.Validate"/> and the matching constructor preconditions
/// (calculations spec §4.1, §3.9). A flexible destination is always allowed; a fixed destination is
/// only allowed when every trigger moment lands on one regular grid (grid-aligned triggering and
/// mutually divisible intervals) with the destination grid equal to the finest participating
/// interval. The constructor performs the same checks and throws on failure.
/// </summary>
[TestClass]
public class ValueCalculationValidateShould
{
	private static readonly CalculationInstruction instruction = (targetTime, sources) => 0;

	private static readonly Duration oneHour = Duration.Parse("PT1H");
	private static readonly Duration twoHours = Duration.Parse("PT2H");

	[TestMethod]
	public void AcceptFlexibleDestinationWithSourceTriggering()
	{
		using var f = new CalculationFixture();
		var source = f.Flexible("src");
		var destination = f.Flexible("dst");
		var triggers = new CalculationTriggerConfig { SourceTriggered = true };

		var result = ValueCalculation.Validate([source], destination, triggers);

		Assert.IsTrue(result.IsValid);
	}

	[TestMethod]
	public void AcceptFlexibleDestinationWithTimer()
	{
		using var f = new CalculationFixture();
		var destination = f.Flexible("dst");
		var triggers = new CalculationTriggerConfig { TimerInterval = oneHour };

		var result = ValueCalculation.Validate([], destination, triggers);

		Assert.IsTrue(result.IsValid);
	}

	[TestMethod]
	public void AcceptFixedDestinationForTimerOnlyOnMatchingGrid()
	{
		using var f = new CalculationFixture();
		var destination = f.Fixed("dst", oneHour);
		var triggers = new CalculationTriggerConfig { TimerInterval = oneHour };

		var result = ValueCalculation.Validate([], destination, triggers);

		Assert.IsTrue(result.IsValid);
	}

	[TestMethod]
	public void AcceptFixedDestinationForFixedSourcesOnFinestGrid()
	{
		using var f = new CalculationFixture();
		var sourceA = f.Fixed("a", oneHour);
		var sourceB = f.Fixed("b", twoHours);
		// The finest participating interval is one hour, so the destination grid must be one hour.
		var destination = f.Fixed("dst", oneHour);
		var triggers = new CalculationTriggerConfig { SourceTriggered = true };

		var result = ValueCalculation.Validate([sourceA, sourceB], destination, triggers);

		Assert.IsTrue(result.IsValid);
	}

	[TestMethod]
	public void ExposeConstructorArgumentsAsProperties()
	{
		using var f = new CalculationFixture();
		var source = f.Flexible("src");
		var destination = f.Flexible("dst");
		var triggers = new CalculationTriggerConfig { SourceTriggered = true };
		IReadOnlyList<TimeSeries> sources = [source];

		var calculation = new ValueCalculation(sources, destination, instruction, triggers);

		Assert.AreSame(sources, calculation.Sources);
		Assert.AreSame(destination, calculation.Destination);
		Assert.AreEqual(instruction, calculation.Instruction);
		Assert.AreSame(triggers, calculation.Triggers);
	}
}
