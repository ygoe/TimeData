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

	[TestMethod]
	public void AcceptSourceTriggeringWithoutDelay()
	{
		var config = new CalculationTriggerConfig
		{
			SourceTriggered = true
		};

		Assert.IsTrue(config.Validate().IsValid);
	}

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

	[TestMethod]
	public void AcceptTimerOnly()
	{
		var config = new CalculationTriggerConfig
		{
			TimerInterval = Duration.Parse("PT1H")
		};

		Assert.IsTrue(config.Validate().IsValid);
	}

	[TestMethod]
	public void RejectNegativeCoalescingDelay()
	{
		var config = new CalculationTriggerConfig
		{
			SourceTriggered = true,
			CoalescingDelay = TimeSpan.FromSeconds(-1),
		};

		var result = config.Validate();

		Assert.IsFalse(result.IsValid);
		Assert.IsFalse(string.IsNullOrEmpty(result.Message));
	}

	[TestMethod]
	public void RejectNegativeTimerInterval()
	{
		var config = new CalculationTriggerConfig
		{
			TimerInterval = Duration.FromHours(-1)
		};

		var result = config.Validate();

		Assert.IsFalse(result.IsValid);
		Assert.IsFalse(string.IsNullOrEmpty(result.Message));
	}

	/// <summary>
	/// A coalescing delay is only meaningful together with source triggering, so a positive delay
	/// without source triggering is a configuration error.
	/// </summary>
	[TestMethod]
	public void RejectCoalescingDelayWithoutSourceTriggering()
	{
		var config = new CalculationTriggerConfig
		{
			SourceTriggered = false,
			CoalescingDelay = TimeSpan.FromMilliseconds(300),
		};

		var result = config.Validate();

		Assert.IsFalse(result.IsValid);
		Assert.IsFalse(string.IsNullOrEmpty(result.Message));
	}
}
