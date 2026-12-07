using Unclassified.TimeData.Calculations;
using Unclassified.TimeData.Storage;

namespace Unclassified.TimeData.UnitTests.Calculations;

#pragma warning disable IDE0039 // Use local function instead of lambda expression

/// <summary>
/// Tests for the <see cref="CalculationTriggerConfig.TimerDelay"/> shift of timer-triggered
/// <see cref="ValueCalculation"/> results. Each aligned grid point <c>G</c> gains an evaluation
/// time <c>E = G + delay</c>. On a flexible destination the whole result grid shifts, so results
/// are stamped at <c>E</c>. On a fixed destination the result is stamped on the grid at <c>G</c> (a
/// fixed series rejects off-grid times), and the delay acts as an emission gate: the grid point
/// appears only once time/data reaches <c>E</c>.
/// </summary>
[TestClass]
public class ValueCalculationTimerDelayShould
{
	private static readonly Duration oneHour = Duration.Parse("PT1H");

	private static CalculationTriggerConfig DelayedTimer => new()
	{
		TimerInterval = oneHour,
		TimerDelay = TimeSpan.FromSeconds(10),
	};

	/// <summary>
	/// On a flexible destination, the result grid shifts: a tick past the shifted grid point
	/// produces a result stamped at <c>G + delay</c>, not on the aligned grid point.
	/// </summary>
	[TestMethod]
	public void StampFlexibleResultsAtShiftedGridPoint()
	{
		using var f = new CalculationFixture();
		var destination = f.Flexible("dst");
		CalculationInstruction instruction = (t, s) => t.Hour;
		using var calculation = new ValueCalculation([], destination, instruction, DelayedTimer);
		calculation.Initialize();

		calculation.Tick(f.At("9:05"));

		var record = destination.Get(f.At("9:00:10"));
		Assert.AreEqual(9, record.Value);
		// The unshifted grid point is not a result time.
		Assert.IsTrue(destination.Get(f.At("9:00")).IsEmpty);
	}

	/// <summary>
	/// A shifted grid point only becomes due once <c>currentTime</c> reaches <c>G + delay</c>: a
	/// tick 5 seconds past the hour (before the 10-second delay) does not yet emit that hour's
	/// result.
	/// </summary>
	[TestMethod]
	public void HoldFlexibleGridPointUntilDelayElapsed()
	{
		using var f = new CalculationFixture();
		var destination = f.Flexible("dst");
		CalculationInstruction instruction = (t, s) => t.Hour;
		using var calculation = new ValueCalculation([], destination, instruction, DelayedTimer);
		calculation.Initialize();

		calculation.Tick(f.At("9:00:05"));   // before 9:00:10 - the 9:00 grid point is not due yet
		Assert.IsTrue(destination.Get(f.At("9:00:10")).IsEmpty);
		Assert.AreEqual(8, destination.Get(f.At("8:00:10")).Value);

		calculation.Tick(f.At("9:00:15"));   // past 9:00:10 - now due
		Assert.AreEqual(9, destination.Get(f.At("9:00:10")).Value);
	}

	/// <summary>
	/// On a fixed destination the result is stamped on the aligned grid (no off-grid exception),
	/// and the delay gates emission: the grid point appears only after <c>G + delay</c>.
	/// </summary>
	[TestMethod]
	public void StampFixedResultsOnGridEmittedAfterDelay()
	{
		using var f = new CalculationFixture();
		var destination = f.Fixed("dst", oneHour);
		CalculationInstruction instruction = (t, s) => t.Hour;
		using var calculation = new ValueCalculation([], destination, instruction, DelayedTimer);
		calculation.Initialize();

		calculation.Tick(f.At("9:00:05"));   // before 9:00:10 - only the 8:00 grid point is due
		Assert.AreEqual(8, destination.Get(f.At("8:00")).Value);
		Assert.IsTrue(destination.Get(f.At("9:00")).IsEmpty);

		calculation.Tick(f.At("9:00:15"));   // past 9:00:10 - the 9:00 grid point is now emitted
		Assert.AreEqual(9, destination.Get(f.At("9:00")).Value);
	}

	/// <summary>
	/// Back-fill produces a shifted grid point only once its evaluation time <c>E = G + delay</c>
	/// falls within the data horizon: a grid point whose <c>E</c> is later than the latest source
	/// record is not yet reconstructed.
	/// </summary>
	[TestMethod]
	public void NotBackFillShiftedGridPointBeyondDataHorizon()
	{
		using var f = new CalculationFixture();
		var source = f.Flexible("src");
		var destination = f.Flexible("dst");
		CalculationInstruction instruction = (t, s) => s[source].Value;
		using var calculation = new ValueCalculation([source], destination, instruction, DelayedTimer);

		// Source triggering is off, so these records only set the horizon and the carried-forward value
		source.AddOrUpdate(new TimeValue(f.At("6:00"), 10));
		source.AddOrUpdate(new TimeValue(f.At("9:00:05"), 20));   // advancedTo = 9:00:05

		calculation.Initialize();   // back-fill over [6:00, 9:00:05]

		// 8:00's evaluation time 8:00:10 is within the horizon; it carries 10 forward
		Assert.AreEqual(10, destination.Get(f.At("8:00:10")).Value);
		// 9:00's evaluation time 9:00:10 is past the latest source record, so it is not produced yet
		Assert.IsTrue(destination.Get(f.At("9:00:10")).IsEmpty);
	}

	/// <summary>
	/// Checks that a tick after several intervals writes a result for each delayed grid time it
	/// passed.
	/// </summary>
	[TestMethod]
	public void FillShiftedGridOverSeveralIntervals()
	{
		using var f = new CalculationFixture();
		var destination = f.Flexible("dst");
		CalculationInstruction instruction = (t, s) => t.Hour;
		using var calculation = new ValueCalculation([], destination, instruction, DelayedTimer);
		calculation.Initialize();
		calculation.Tick(f.At("9:05"));

		calculation.Tick(f.At("11:05"));

		var records = destination.GetRange(f.At("8:00"), f.At("12:00")).ToList();
		Assert.AreSequenceEqual(
			[f.At("9:00:10"), f.At("10:00:10"), f.At("11:00:10")],
			records.Select(r => r.Time));
	}

	/// <summary>
	/// Checks that a restarted calculation continues the delayed timer grid after the last result,
	/// stamped at the delayed times in a flexible destination and on the grid in a fixed one.
	/// </summary>
	[TestMethod]
	[DataRow(true)]
	[DataRow(false)]
	public void ContinueShiftedGridAfterRestart(bool isFixedDestination)
	{
		using var f = new CalculationFixture();
		TimeSeries destination = isFixedDestination ? f.Fixed("dst", oneHour) : f.Flexible("dst");
		CalculationInstruction instruction = (t, s) => t.Hour;
		using (var beforeRestart = new ValueCalculation([], destination, instruction, DelayedTimer))
		{
			beforeRestart.Initialize();
			beforeRestart.Tick(f.At("9:05"));
		}
		using var calculation = new ValueCalculation([], destination, instruction, DelayedTimer);
		calculation.Initialize();

		calculation.Tick(f.At("11:05"));

		string[] stamps = isFixedDestination ?
			["9:00", "10:00", "11:00"] :
			["9:00:10", "10:00:10", "11:00:10"];
		var records = destination.GetRange(f.At("8:00"), f.At("12:00")).ToList();
		Assert.AreSequenceEqual(stamps.Select(f.At), records.Select(r => r.Time));
		Assert.AreSequenceEqual([9.0, 10, 11], records.Select(r => r.Value));
	}
}
