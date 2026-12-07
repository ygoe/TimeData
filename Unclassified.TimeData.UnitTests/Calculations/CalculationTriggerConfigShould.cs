using Unclassified.TimeData.Calculations;

namespace Unclassified.TimeData.UnitTests.Calculations;

/// <summary>
/// Tests for <see cref="CalculationTriggerConfig.Validate"/>, which checks only the trigger
/// settings' own internal consistency (non-negative durations, and a coalescing delay only
/// alongside source triggering). The source- and destination-dependent checks belong to each
/// calculation kind's static validation, not here (calculations spec §3.3, §3.9).
/// </summary>
[TestClass]
public class CalculationTriggerConfigShould
{
	/// <summary>
	/// A config with no triggers at all is internally consistent and therefore valid (it just
	/// produces no output; "using none yields no output" is a host choice, not a config error).
	/// </summary>
	[TestMethod]
	public void AcceptDefaultConfig()
	{
		var result = new CalculationTriggerConfig().Validate();

		Assert.IsTrue(result.IsValid);
	}

	/// <summary>
	/// Checks that source triggering without a coalescing delay is valid.
	/// </summary>
	[TestMethod]
	public void AcceptSourceTriggeringWithoutDelay()
	{
		var config = new CalculationTriggerConfig
		{
			SourceTriggered = true
		};

		Assert.IsTrue(config.Validate().IsValid);
	}

	/// <summary>
	/// Checks that source triggering with a positive coalescing delay is valid.
	/// </summary>
	[TestMethod]
	public void AcceptSourceTriggeringWithPositiveDelay()
	{
		var config = new CalculationTriggerConfig
		{
			SourceTriggered = true,
			CoalescingDelay = TimeSpan.FromMilliseconds(300),
		};

		Assert.IsTrue(config.Validate().IsValid);
	}

	/// <summary>
	/// Checks that a timer interval without source triggering is valid.
	/// </summary>
	[TestMethod]
	public void AcceptTimerOnly()
	{
		var config = new CalculationTriggerConfig
		{
			TimerInterval = Duration.Parse("PT1H")
		};

		Assert.IsTrue(config.Validate().IsValid);
	}

	/// <summary>
	/// Checks that a timer delay shorter than the timer interval is valid.
	/// </summary>
	[TestMethod]
	public void AcceptTimerDelayShorterThanInterval()
	{
		var config = new CalculationTriggerConfig
		{
			TimerInterval = Duration.Parse("PT15M"),
			TimerDelay = TimeSpan.FromSeconds(10),
		};

		Assert.IsTrue(config.Validate().IsValid);
	}

	/// <summary>
	/// Checks that a timer interval with the default timer delay is valid.
	/// </summary>
	[TestMethod]
	public void AcceptDefaultTimerDelay()
	{
		var config = new CalculationTriggerConfig
		{
			TimerInterval = Duration.Parse("PT15M")
		};

		Assert.IsTrue(config.Validate().IsValid);
	}
}
