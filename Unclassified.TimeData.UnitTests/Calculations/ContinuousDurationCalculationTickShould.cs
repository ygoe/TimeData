using Unclassified.TimeData.Calculations;

namespace Unclassified.TimeData.UnitTests.Calculations;

#pragma warning disable IDE0039 // Use local function instead of lambda expression

/// <summary>
/// Tests for <see cref="ContinuousDurationCalculation.Tick"/> (calculations spec §3.4, §5.5). A
/// tick re-evaluates the condition as of the current time, catching a time-dependent transition
/// that no source change would signal. It refreshes the live running value while still true,
/// finalizes when the condition just turned false or unknown, and starts an episode when it just
/// turned true, but never persists a value by itself.
/// </summary>
[TestClass]
public class ContinuousDurationCalculationTickShould
{
	private static readonly TimeSpan maxDowntime = TimeSpan.FromMinutes(1);
	private static readonly Duration oneHour = Duration.Parse("PT1H");

	/// <summary>
	/// Checks that a tick while the condition stays true revokes the running value and emits a grown
	/// one, without storing anything.
	/// </summary>
	[TestMethod]
	public void RefreshRunningValueWhileStillTrueWithoutPersisting()
	{
		using var f = new CalculationFixture();
		var source = f.Flexible("src");
		var destination = f.Flexible("dst");
		f.Capture(destination);
		CalculationInstruction instruction = (t, s) => s[source].Value;
		var triggers = new CalculationTriggerConfig
		{
			SourceTriggered = true,
			TimerInterval = oneHour
		};
		using var calculation = new ContinuousDurationCalculation([source], destination, instruction, triggers)
		{
			MaxContinuousDowntime = maxDowntime,
		};
		calculation.Initialize();

		source.AddOrUpdate(new TimeValue(f.At("6:00"), 1)); // true, running 0 at 6:00
		calculation.Tick(f.At("6:05"));                     // still true, refresh running value

		// Nothing is persisted by a tick.
		Assert.IsEmpty(destination.GetRange(f.At("5:00"), f.At("7:00")));
		// The previous running value is revoked and a grown one re-emitted.
		Assert.Contains(r => r.IsEmpty && r.Time == f.At("6:00"), f.Emitted);
		var refreshed = f.Emitted.Last(r => !r.IsEmpty);
		Assert.AreEqual(f.At("6:05"), refreshed.Time);
		Assert.AreEqual(300, refreshed.Value);
		Assert.IsTrue(refreshed.IsProvisional);
	}

	/// <summary>
	/// A time-dependent condition that turns false with no source change is caught by a tick, which
	/// finalizes the episode at the current time.
	/// </summary>
	[TestMethod]
	public void FinalizeWhenTimeDependentConditionTurnedFalse()
	{
		using var f = new CalculationFixture();
		var destination = f.Flexible("dst");
		// Condition depends on time only: true before 6:05, false afterwards.
		CalculationInstruction instruction = (t, s) => t < f.At("6:05") ? 1 : 0;
		var triggers = new CalculationTriggerConfig
		{
			TimerInterval = oneHour
		};
		using var calculation = new ContinuousDurationCalculation([], destination, instruction, triggers)
		{
			MaxContinuousDowntime = maxDowntime,
		};
		calculation.Initialize();

		calculation.Tick(f.At("6:00")); // true, episode starts
		calculation.Tick(f.At("6:10")); // false, episode ends at the current time

		Assert.AreEqual(600, destination.Get(f.At("6:10")).Value); // (6:10 - 6:00) = 600 seconds
	}

	/// <summary>
	/// A time-dependent condition that turns true with no source change is caught by a tick, which
	/// starts an episode and emits the provisional running value 0.
	/// </summary>
	[TestMethod]
	public void StartEpisodeWhenTimeDependentConditionTurnedTrue()
	{
		using var f = new CalculationFixture();
		var destination = f.Flexible("dst");
		f.Capture(destination);
		// Condition depends on time only: false before 6:05, true afterwards.
		CalculationInstruction instruction = (t, s) => t >= f.At("6:05") ? 1 : 0;
		var triggers = new CalculationTriggerConfig
		{
			TimerInterval = oneHour
		};
		using var calculation = new ContinuousDurationCalculation([], destination, instruction, triggers)
		{
			MaxContinuousDowntime = maxDowntime,
		};
		calculation.Initialize();

		calculation.Tick(f.At("6:00")); // false, no episode
		calculation.Tick(f.At("6:10")); // true, episode starts

		var running = f.Emitted.Last(r => !r.IsEmpty);
		Assert.AreEqual(f.At("6:10"), running.Time);
		Assert.AreEqual(0, running.Value);
		Assert.IsTrue(running.IsProvisional);
		// The running value is not persisted.
		Assert.IsEmpty(destination.GetRange(f.At("5:00"), f.At("7:00")));
	}

	/// <summary>
	/// Checks that a tick at a threshold time computed by the host from the running value emits the
	/// running value at that time, and a later tick stores the single final record.
	/// </summary>
	[TestMethod]
	public void RefreshAndFinalizeThroughHostThresholdTimer()
	{
		using var f = new CalculationFixture();
		var source = f.Flexible("src");
		var destination = f.Flexible("dst");
		f.Capture(destination);
		// True while the source is set, until 6:05
		CalculationInstruction instruction = (t, s) => s[source].Value != 0 && t < f.At("6:05") ? 1 : 0;
		var triggers = new CalculationTriggerConfig { SourceTriggered = true };
		using var calculation = new ContinuousDurationCalculation([source], destination, instruction, triggers)
		{
			MaxContinuousDowntime = maxDowntime,
		};
		calculation.Initialize();
		source.AddOrUpdate(new TimeValue(f.At("6:00"), 1));
		// The host arms its own timer for "longer than one minute" from the running value's baseline
		var start = f.Emitted.Last(r => !r.IsEmpty);
		var threshold = start.Time.AddSeconds(start.Value + 60);

		calculation.Tick(threshold);
		var atThreshold = f.Emitted.Last(r => !r.IsEmpty);
		calculation.Tick(f.At("6:05"));

		Assert.AreEqual(f.At("6:01"), atThreshold.Time);
		Assert.AreEqual(60, atThreshold.Value);
		Assert.IsTrue(atThreshold.IsProvisional);
		Assert.AreEqual(300, destination.Get(f.At("6:05")).Value);
		Assert.HasCount(1, destination.GetRange(f.At("5:00"), f.At("7:00")));
	}
}
