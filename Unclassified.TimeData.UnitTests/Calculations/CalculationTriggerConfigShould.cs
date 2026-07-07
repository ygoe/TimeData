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
	public void AcceptTimerDelayShorterThanInterval()
	{
		var config = new CalculationTriggerConfig
		{
			TimerInterval = Duration.Parse("PT15M"),
			TimerDelay = TimeSpan.FromSeconds(10),
		};

		Assert.IsTrue(config.Validate().IsValid);
	}

	[TestMethod]
	public void AcceptDefaultTimerDelay()
	{
		var config = new CalculationTriggerConfig
		{
			TimerInterval = Duration.Parse("PT15M")
		};

		Assert.IsTrue(config.Validate().IsValid);
	}

	[TestMethod]
	public void RejectNegativeTimerDelay()
	{
		var config = new CalculationTriggerConfig
		{
			TimerInterval = Duration.Parse("PT15M"),
			TimerDelay = TimeSpan.FromSeconds(-1),
		};

		var result = config.Validate();

		Assert.IsFalse(result.IsValid);
		Assert.IsFalse(string.IsNullOrEmpty(result.Message));
	}

	[TestMethod]
	public void RejectTimerDelayWithoutTimerInterval()
	{
		var config = new CalculationTriggerConfig
		{
			TimerDelay = TimeSpan.FromSeconds(10)
		};

		var result = config.Validate();

		Assert.IsFalse(result.IsValid);
		Assert.IsFalse(string.IsNullOrEmpty(result.Message));
	}

	/// <summary>
	/// The delay must stay strictly within one grid cell, so a delay equal to (or longer than) the
	/// interval is rejected.
	/// </summary>
	[TestMethod]
	public void RejectTimerDelayNotShorterThanInterval()
	{
		var config = new CalculationTriggerConfig
		{
			TimerInterval = Duration.Parse("PT15M"),
			TimerDelay = TimeSpan.FromMinutes(15),
		};

		var result = config.Validate();

		Assert.IsFalse(result.IsValid);
		Assert.IsFalse(string.IsNullOrEmpty(result.Message));
	}

	/// <summary>
	/// A month-based interval is checked against its shortest possible length (28 days, February),
	/// not the 30-day average, so a delay of 28 days or more on a one-month interval is rejected.
	/// </summary>
	[TestMethod]
	public void RejectTimerDelayReachingShortestMonth()
	{
		var config = new CalculationTriggerConfig
		{
			TimerInterval = Duration.Parse("P1M"),
			TimerDelay = TimeSpan.FromDays(28),
		};

		var result = config.Validate();

		Assert.IsFalse(result.IsValid);
		Assert.IsFalse(string.IsNullOrEmpty(result.Message));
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
