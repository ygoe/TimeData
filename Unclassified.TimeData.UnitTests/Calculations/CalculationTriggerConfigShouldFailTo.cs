using Unclassified.TimeData.Calculations;

namespace Unclassified.TimeData.UnitTests.Calculations;

/// <summary>
/// Shows which trigger settings <see cref="CalculationTriggerConfig.Validate"/> reports as
/// inconsistent.
/// </summary>
[TestClass]
public class CalculationTriggerConfigShouldFailTo
{
	/// <summary>
	/// Checks that a negative timer delay is reported as invalid with a message.
	/// </summary>
	[TestMethod]
	public void ValidateNegativeTimerDelay()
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

	/// <summary>
	/// Checks that a timer delay without a timer interval is reported as invalid with a message.
	/// </summary>
	[TestMethod]
	public void ValidateTimerDelayWithoutTimerInterval()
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
	public void ValidateTimerDelayNotShorterThanInterval()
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
	public void ValidateTimerDelayReachingShortestMonth()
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

	/// <summary>
	/// Checks that a negative coalescing delay is reported as invalid with a message.
	/// </summary>
	[TestMethod]
	public void ValidateNegativeCoalescingDelay()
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

	/// <summary>
	/// Checks that a negative timer interval is reported as invalid with a message.
	/// </summary>
	[TestMethod]
	public void ValidateNegativeTimerInterval()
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
	public void ValidateCoalescingDelayWithoutSourceTriggering()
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
