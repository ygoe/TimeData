using Unclassified.TimeData.Calculations;
using Unclassified.TimeData.Storage;
using Unclassified.TimeData.UnitTests.Helpers;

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
	private static readonly Duration threeHours = Duration.Parse("PT3H");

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
	public void RejectFixedDestinationWhenSourceTriggeredFromFlexibleSource()
	{
		using var f = new CalculationFixture();
		var source = f.Flexible("src");
		var destination = f.Fixed("dst", oneHour);
		var triggers = new CalculationTriggerConfig { SourceTriggered = true };

		var result = ValueCalculation.Validate([source], destination, triggers);

		Assert.IsFalse(result.IsValid);
		Assert.IsFalse(string.IsNullOrEmpty(result.Message));
	}

	[TestMethod]
	public void RejectFixedDestinationCoarserThanFinestInterval()
	{
		using var f = new CalculationFixture();
		// Timer grid is one hour but the destination grid is two hours: two results would fall into
		// the same slot.
		var destination = f.Fixed("dst", twoHours);
		var triggers = new CalculationTriggerConfig { TimerInterval = oneHour };

		var result = ValueCalculation.Validate([], destination, triggers);

		Assert.IsFalse(result.IsValid);
		Assert.IsFalse(string.IsNullOrEmpty(result.Message));
	}

	[TestMethod]
	public void RejectFixedDestinationFinerThanFinestInterval()
	{
		using var f = new CalculationFixture();
		// Timer grid is one hour but the destination grid is 30 minutes: slots would be skipped.
		var destination = f.Fixed("dst", Duration.FromMinutes(30));
		var triggers = new CalculationTriggerConfig { TimerInterval = oneHour };

		var result = ValueCalculation.Validate([], destination, triggers);

		Assert.IsFalse(result.IsValid);
		Assert.IsFalse(string.IsNullOrEmpty(result.Message));
	}

	[TestMethod]
	public void RejectFixedDestinationForNonMutuallyDivisibleIntervals()
	{
		using var f = new CalculationFixture();
		// Two and three hours are not mutually divisible, so no single regular grid exists.
		var sourceA = f.Fixed("a", twoHours);
		var sourceB = f.Fixed("b", threeHours);
		var destination = f.Fixed("dst", oneHour);
		var triggers = new CalculationTriggerConfig { SourceTriggered = true };

		var result = ValueCalculation.Validate([sourceA, sourceB], destination, triggers);

		Assert.IsFalse(result.IsValid);
		Assert.IsFalse(string.IsNullOrEmpty(result.Message));
	}

	/// <summary>
	/// The calculation's validation composes the trigger config's own self-check, so an internally
	/// inconsistent trigger config fails even with an always-valid flexible destination.
	/// </summary>
	[TestMethod]
	public void ComposeTriggerConfigSelfCheck()
	{
		using var f = new CalculationFixture();
		var destination = f.Flexible("dst");
		var triggers = new CalculationTriggerConfig
		{
			SourceTriggered = true,
			CoalescingDelay = TimeSpan.FromSeconds(-1),
		};

		var result = ValueCalculation.Validate([f.Flexible("src")], destination, triggers);

		Assert.IsFalse(result.IsValid);
	}

	[TestMethod]
	public void ThrowFromConstructorWhenValidationFails()
	{
		using var f = new CalculationFixture();
		var source = f.Flexible("src");
		var destination = f.Fixed("dst", oneHour);
		var triggers = new CalculationTriggerConfig { SourceTriggered = true };

		Assert.ThrowsException<ArgumentException>(() =>
			new ValueCalculation([source], destination, instruction, triggers));
	}

	[TestMethod]
	public void ThrowFromConstructorOnNullInstruction()
	{
		using var f = new CalculationFixture();
		var source = f.Flexible("src");
		var destination = f.Flexible("dst");
		var triggers = new CalculationTriggerConfig { SourceTriggered = true };

		Assert.ThrowsException<ArgumentNullException>(() =>
			new ValueCalculation([source], destination, null!, triggers));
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
