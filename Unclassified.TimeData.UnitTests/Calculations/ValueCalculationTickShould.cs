using Unclassified.TimeData.Calculations;
using Unclassified.TimeData.UnitTests.Helpers;

namespace Unclassified.TimeData.UnitTests.Calculations;

#pragma warning disable IDE0039 // Use local function instead of lambda expression

/// <summary>
/// Tests for timer-triggered <see cref="ValueCalculation"/> results driven by the host's
/// <see cref="Calculation.Tick"/> call (calculations spec §3.4, §4.1). The library owns no timer;
/// each tick produces results at every interval-aligned grid point from the last produced one up to
/// the floored <c>currentTime</c>, reconstructing each by carry-forward. A zero-source calculation
/// is driven purely by these ticks.
/// </summary>
[TestClass]
public class ValueCalculationTickShould
{
	private static readonly Duration oneHour = Duration.Parse("PT1H");

	private static CalculationTriggerConfig TimerOnly => new() { TimerInterval = oneHour };

	/// <summary>
	/// A single tick produces one result at the interval-aligned grid point, with <c>currentTime</c>
	/// floored to the interval, stamped at the aligned tick rather than the exact call moment.
	/// </summary>
	[TestMethod]
	public void ProduceResultAtFlooredAlignedTick()
	{
		using var f = new CalculationFixture();
		var destination = f.Flexible("dst");
		CalculationInstruction instruction = (t, s) => t.Hour;
		using var calculation = new ValueCalculation([], destination, instruction, TimerOnly);
		calculation.Initialize();

		calculation.Tick(f.At("9:05"));

		var record = destination.Get(f.At("9:00"));
		Assert.AreEqual(9, record.Value);
		Assert.AreEqual(f.At("9:00"), record.Time);
		// The first tick produces only the current floored grid point, not history or the future.
		Assert.IsTrue(destination.Get(f.At("8:00")).IsEmpty);
		Assert.IsTrue(destination.Get(f.At("10:00")).IsEmpty);
	}

	/// <summary>
	/// A later tick fills every interval from the last produced grid point up to the floored
	/// <c>currentTime</c> (the multi-interval fill).
	/// </summary>
	[TestMethod]
	public void FillAllIntervalsUpToCurrentTime()
	{
		using var f = new CalculationFixture();
		var destination = f.Flexible("dst");
		CalculationInstruction instruction = (t, s) => t.Hour;
		using var calculation = new ValueCalculation([], destination, instruction, TimerOnly);
		calculation.Initialize();

		calculation.Tick(f.At("9:00"));
		calculation.Tick(f.At("11:00"));

		Assert.AreEqual(9, destination.Get(f.At("9:00")).Value);
		Assert.AreEqual(10, destination.Get(f.At("10:00")).Value);
		Assert.AreEqual(11, destination.Get(f.At("11:00")).Value);
	}

	/// <summary>
	/// Timer ticks reconstruct each source's value by carry-forward, so grid points after a source
	/// record carry that record's value forward. This is the same replay the empty-destination
	/// back-fill performs for past timer ticks.
	/// </summary>
	[TestMethod]
	public void ReconstructSourceValueByCarryForwardOnTick()
	{
		using var f = new CalculationFixture();
		var source = f.Flexible("src");
		var destination = f.Flexible("dst");
		CalculationInstruction instruction = (t, s) => s[source].Value;
		using var calculation = new ValueCalculation([source], destination, instruction, TimerOnly);
		calculation.Initialize();

		// Source triggering is off, so these records only update the carried-forward value.
		source.AddOrUpdate(new TimeValue(f.At("6:00"), 10));
		calculation.Tick(f.At("7:00"));    // 7:00 carries 10 forward
		source.AddOrUpdate(new TimeValue(f.At("7:30"), 20));
		calculation.Tick(f.At("9:00"));    // 8:00 and 9:00 carry 20 forward

		Assert.AreEqual(10, destination.Get(f.At("7:00")).Value);
		Assert.AreEqual(20, destination.Get(f.At("8:00")).Value);
		Assert.AreEqual(20, destination.Get(f.At("9:00")).Value);
	}
}
