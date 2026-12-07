using Unclassified.TimeData.Calculations;

namespace Unclassified.TimeData.UnitTests.Calculations;

/// <summary>
/// Shows how <see cref="ValueCalculation.Validate"/> and the constructor reject invalid arguments.
/// </summary>
[TestClass]
public class ValueCalculationShouldFailTo
{
	private static readonly CalculationInstruction instruction = (targetTime, sources) => 0;

	private static readonly Duration oneHour = Duration.Parse("PT1H");
	private static readonly Duration twoHours = Duration.Parse("PT2H");
	private static readonly Duration threeHours = Duration.Parse("PT3H");

	/// <summary>
	/// Checks that a fixed destination for a flexible source with source triggering is reported as
	/// invalid with a message.
	/// </summary>
	[TestMethod]
	public void ValidateFixedDestinationForFlexibleSourceTriggering()
	{
		using var f = new CalculationFixture();
		var source = f.Flexible("src");
		var destination = f.Fixed("dst", oneHour);
		var triggers = new CalculationTriggerConfig { SourceTriggered = true };

		var result = ValueCalculation.Validate([source], destination, triggers);

		Assert.IsFalse(result.IsValid);
		Assert.IsFalse(string.IsNullOrEmpty(result.Message));
	}

	/// <summary>
	/// Checks that a fixed destination with a longer interval than the timer is reported as invalid
	/// with a message.
	/// </summary>
	[TestMethod]
	public void ValidateFixedDestinationCoarserThanFinestInterval()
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

	/// <summary>
	/// Checks that a fixed destination with a shorter interval than the timer is reported as invalid
	/// with a message.
	/// </summary>
	[TestMethod]
	public void ValidateFixedDestinationFinerThanFinestInterval()
	{
		using var f = new CalculationFixture();
		// Timer grid is one hour but the destination grid is 30 minutes: slots would be skipped.
		var destination = f.Fixed("dst", Duration.FromMinutes(30));
		var triggers = new CalculationTriggerConfig { TimerInterval = oneHour };

		var result = ValueCalculation.Validate([], destination, triggers);

		Assert.IsFalse(result.IsValid);
		Assert.IsFalse(string.IsNullOrEmpty(result.Message));
	}

	/// <summary>
	/// Checks that a fixed destination for sources whose intervals do not divide each other is
	/// reported as invalid with a message.
	/// </summary>
	[TestMethod]
	public void ValidateFixedDestinationForNonDivisibleIntervals()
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
	public void ValidateInconsistentTriggerConfig()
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

	/// <summary>
	/// Checks that the constructor throws an <see cref="ArgumentException"/> for a wiring that fails
	/// validation.
	/// </summary>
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
			new ValueCalculation([source], destination, null!, triggers));
	}
}
