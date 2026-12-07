using Unclassified.TimeData.Calculations;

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
		// The first tick produces only the current floored grid point, not history or the future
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

		// Source triggering is off, so these records only update the carried-forward value
		source.AddOrUpdate(new TimeValue(f.At("6:00"), 10));
		calculation.Tick(f.At("7:00"));    // 7:00 carries 10 forward
		source.AddOrUpdate(new TimeValue(f.At("7:30"), 20));
		calculation.Tick(f.At("9:00"));    // 8:00 and 9:00 carry 20 forward

		Assert.AreEqual(10, destination.Get(f.At("7:00")).Value);
		Assert.AreEqual(20, destination.Get(f.At("8:00")).Value);
		Assert.AreEqual(20, destination.Get(f.At("9:00")).Value);
	}

	/// <summary>
	/// A source without any data makes every tick in a catch-up range unproductive, so the range is
	/// skipped instead of walked interval by interval.
	/// </summary>
	/// <remarks>
	/// This is the start-up case where the sources' retention elapsed while the destination still
	/// holds its last result: the gap between them grows with every day, and walking it re-reads
	/// absent sources once per interval.
	/// </remarks>
	[TestMethod]
	public void SkipCatchUpRangeWhenASourceHasNoData()
	{
		using var f = new CalculationFixture();
		var source = f.Flexible("src");
		var destination = f.Flexible("dst");
		int instructionCalls = 0;
		CalculationInstruction instruction = (t, s) =>
		{
			instructionCalls++;
			return s[source].Value;
		};

		// A leftover result from an earlier run; the source has since lost all its data
		destination.AddOrUpdate(new TimeValue(f.At("0:00"), 42));
		using var calculation = new ValueCalculation([source], destination, instruction, TimerOnly);
		calculation.Initialize();
		f.Capture(destination);

		calculation.Tick(f.At("20:00"));

		// 20 hourly ticks lie between the leftover result and the tick time
		Assert.AreEqual(0, instructionCalls);
		Assert.IsEmpty(f.Emitted);
	}

	/// <summary>
	/// The skipped catch-up range still advances the tick grid, so the next tick continues from the
	/// current moment rather than replaying the same unproductive range again.
	/// </summary>
	[TestMethod]
	public void ResumeAtCurrentMomentAfterSkippedCatchUpRange()
	{
		using var f = new CalculationFixture();
		var source = f.Flexible("src");
		var destination = f.Flexible("dst");
		CalculationInstruction instruction = (t, s) => s[source].Value;

		destination.AddOrUpdate(new TimeValue(f.At("0:00"), 42));
		using var calculation = new ValueCalculation([source], destination, instruction, TimerOnly);
		calculation.Initialize();

		calculation.Tick(f.At("20:00"));   // skipped: the source has no data
		source.AddOrUpdate(new TimeValue(f.At("20:30"), 7));
		calculation.Tick(f.At("21:00"));

		Assert.AreEqual(7, destination.Get(f.At("21:00")).Value);
		// The skipped range is not filled retroactively once the source has data again
		Assert.IsTrue(destination.Get(f.At("10:00")).IsEmpty);
		Assert.IsTrue(destination.Get(f.At("20:00")).IsEmpty);
	}

	/// <summary>
	/// When the sources do have data but start later than the catch-up range, the range is clamped
	/// to the start point (the latest of all sources' first-record times) instead of walking the
	/// intervals before it, which could not produce a result anyway.
	/// </summary>
	[TestMethod]
	public void StartCatchUpRangeAtTheSourceStartPoint()
	{
		using var f = new CalculationFixture();
		var source = f.Flexible("src");
		var destination = f.Flexible("dst");
		int instructionCalls = 0;
		CalculationInstruction instruction = (t, s) =>
		{
			instructionCalls++;
			return s[source].Value;
		};

		destination.AddOrUpdate(new TimeValue(f.At("0:00"), 42));
		using var calculation = new ValueCalculation([source], destination, instruction, TimerOnly);
		calculation.Initialize();

		source.AddOrUpdate(new TimeValue(f.At("17:30"), 5));
		calculation.Tick(f.At("20:00"));

		// Only 18:00, 19:00 and 20:00 are reachable; 1:00 to 17:00 are before the start point
		Assert.AreEqual(3, instructionCalls);
		Assert.AreEqual(5, destination.Get(f.At("18:00")).Value);
		Assert.AreEqual(5, destination.Get(f.At("20:00")).Value);
		Assert.IsTrue(destination.Get(f.At("17:00")).IsEmpty);
	}

	/// <summary>
	/// A tick that produces nothing does not write a delete marker where no record exists.
	/// </summary>
	/// <remarks>
	/// On a flexible destination a delete is an append, so an unproductive tick would otherwise
	/// grow the file on every run while leaving every read result unchanged.
	/// </remarks>
	[TestMethod]
	public void NotWriteDeleteMarkerWhereNoResultExists()
	{
		using var f = new CalculationFixture();
		var source = f.Flexible("src");
		var destination = f.Flexible("dst");
		CalculationInstruction instruction = (t, s) => s[source].Value;
		using var calculation = new ValueCalculation([source], destination, instruction, TimerOnly);
		calculation.Initialize();
		f.Capture(destination);

		// The source has no value at this moment, so the tick produces nothing
		calculation.Tick(f.At("9:00"));

		Assert.IsEmpty(f.Emitted);
	}

	/// <summary>
	/// Consecutive missing results write only the first record of the run (spec §4.2). A run lasts
	/// until a source delivers again, so writing each moment would add a record per tick that only
	/// repeats what the first already says.
	/// </summary>
	[TestMethod]
	public void WriteOnlyTheFirstResultOfAMissingRun()
	{
		using var f = new CalculationFixture();
		var source = f.Flexible("src");
		var destination = f.Flexible("dst");
		CalculationInstruction instruction = (t, s) => s[source].Value;
		using var calculation = new ValueCalculation([source], destination, instruction, TimerOnly);
		calculation.Initialize();

		source.AddOrUpdate(new TimeValue(f.At("5:30"), 0, TimeValueFlags.Missing));
		calculation.Tick(f.At("6:00"));
		calculation.Tick(f.At("7:00"));
		calculation.Tick(f.At("8:00"));

		Assert.IsTrue(destination.Get(f.At("6:00")).IsMissing);
		Assert.IsTrue(destination.Get(f.At("7:00")).IsEmpty);
		Assert.IsTrue(destination.Get(f.At("8:00")).IsEmpty);
	}

	/// <summary>
	/// A missing run ends as soon as a source delivers a usable value again, so a later missing run
	/// writes its own first record instead of being swallowed by the earlier one.
	/// </summary>
	[TestMethod]
	public void StartANewRecordForEachMissingRun()
	{
		using var f = new CalculationFixture();
		var source = f.Flexible("src");
		var destination = f.Flexible("dst");
		CalculationInstruction instruction = (t, s) => s[source].Value;
		using var calculation = new ValueCalculation([source], destination, instruction, TimerOnly);
		calculation.Initialize();

		source.AddOrUpdate(new TimeValue(f.At("5:30"), 0, TimeValueFlags.Missing));
		calculation.Tick(f.At("6:00"));
		source.AddOrUpdate(new TimeValue(f.At("6:30"), 12));
		calculation.Tick(f.At("7:00"));
		source.AddOrUpdate(new TimeValue(f.At("7:30"), 0, TimeValueFlags.Missing));
		calculation.Tick(f.At("8:00"));

		Assert.IsTrue(destination.Get(f.At("6:00")).IsMissing);
		Assert.AreEqual(12, destination.Get(f.At("7:00")).Value);
		Assert.IsTrue(destination.Get(f.At("8:00")).IsMissing);
	}

	/// <summary>
	/// A catch-up range holding no source record reconstructs the same missing inputs at every tick,
	/// so it is evaluated once rather than walked interval by interval (spec §4.2). This is the
	/// restart case where the sources went quiet long before the application came back.
	/// </summary>
	[TestMethod]
	public void CollapseACatchUpRangeWithAMissingInput()
	{
		using var f = new CalculationFixture();
		var source = f.Flexible("src");
		var destination = f.Flexible("dst");
		int instructionCalls = 0;
		CalculationInstruction instruction = (t, s) =>
		{
			instructionCalls++;
			return s[source].Value;
		};

		// The source went missing long ago and the destination still holds that run's first record
		source.AddOrUpdate(new TimeValue(f.At("1:00"), 0, TimeValueFlags.Missing));
		destination.AddOrUpdate(new TimeValue(f.At("2:00"), 0, TimeValueFlags.Missing));
		using var calculation = new ValueCalculation([source], destination, instruction, TimerOnly);
		calculation.Initialize();
		f.Capture(destination);

		calculation.Tick(f.At("20:00"));

		// The run is already open, so the collapsed range writes nothing and calls nothing
		Assert.AreEqual(0, instructionCalls);
		Assert.IsEmpty(f.Emitted);
		// None of the 18 skipped grid points got a record of its own
		Assert.IsTrue(destination.Get(f.At("10:00")).IsEmpty);
		Assert.IsTrue(destination.Get(f.At("20:00")).IsEmpty);
	}

	/// <summary>
	/// A source record inside the catch-up range changes the inputs partway through, so the range
	/// is walked normally instead of being collapsed.
	/// </summary>
	[TestMethod]
	public void NotCollapseACatchUpRangeContainingASourceRecord()
	{
		using var f = new CalculationFixture();
		var source = f.Flexible("src");
		var destination = f.Flexible("dst");
		CalculationInstruction instruction = (t, s) => s[source].Value;

		source.AddOrUpdate(new TimeValue(f.At("1:00"), 0, TimeValueFlags.Missing));
		destination.AddOrUpdate(new TimeValue(f.At("2:00"), 0, TimeValueFlags.Missing));
		using var calculation = new ValueCalculation([source], destination, instruction, TimerOnly);
		calculation.Initialize();

		// The source recovers in the middle of the range the next tick has to catch up over
		source.AddOrUpdate(new TimeValue(f.At("5:30"), 7));
		calculation.Tick(f.At("8:00"));

		Assert.AreEqual(7, destination.Get(f.At("6:00")).Value);
		Assert.AreEqual(7, destination.Get(f.At("8:00")).Value);
	}

	/// <summary>
	/// A tick that produces nothing still deletes an existing result at that time, so a stale
	/// record left by an earlier run does not survive.
	/// </summary>
	[TestMethod]
	public void DeleteExistingResultWhenTickProducesNothing()
	{
		using var f = new CalculationFixture();
		var source = f.Flexible("src");
		var destination = f.Flexible("dst");
		CalculationInstruction instruction = (t, s) => s[source].Value > 0 ? s[source].Value : null;
		using var calculation = new ValueCalculation([source], destination, instruction, TimerOnly);
		calculation.Initialize();

		source.AddOrUpdate(new TimeValue(f.At("8:30"), 5));
		calculation.Tick(f.At("9:00"));
		Assert.AreEqual(5, destination.Get(f.At("9:00")).Value);

		// The instruction now returns "nothing" for the same grid point, which removes the record
		source.AddOrUpdate(new TimeValue(f.At("8:45"), 0));
		calculation.Recalculate(f.At("9:00"));

		Assert.IsTrue(destination.Get(f.At("9:00")).IsEmpty);
	}

	/// <summary>
	/// Checks that a timer shorter than the time between source records evaluates a time-dependent
	/// instruction again at each grid time between them.
	/// </summary>
	[TestMethod]
	public void ReEmitBetweenSourceChangesWithShorterTimer()
	{
		using var f = new CalculationFixture();
		var source = f.Flexible("src");
		var destination = f.Flexible("dst");
		// Also depends on the time, like a rule using the sun's position
		CalculationInstruction instruction = (t, s) => s[source].Value + t.Minute;
		var triggers = new CalculationTriggerConfig
		{
			SourceTriggered = true,
			TimerInterval = Duration.Parse("PT15M"),
		};
		using var calculation = new ValueCalculation([source], destination, instruction, triggers);
		calculation.Initialize();
		source.AddOrUpdate(new TimeValue(f.At("6:00"), 100));
		calculation.Tick(f.At("6:00"));

		calculation.Tick(f.At("6:50"));
		source.AddOrUpdate(new TimeValue(f.At("7:00"), 200));

		Assert.AreEqual(100, destination.Get(f.At("6:00")).Value);
		Assert.AreEqual(115, destination.Get(f.At("6:15")).Value);
		Assert.AreEqual(130, destination.Get(f.At("6:30")).Value);
		Assert.AreEqual(145, destination.Get(f.At("6:45")).Value);
		Assert.AreEqual(200, destination.Get(f.At("7:00")).Value);
	}
}
