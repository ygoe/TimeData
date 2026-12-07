using Unclassified.TimeData.Calculations;

namespace Unclassified.TimeData.UnitTests.Calculations;

#pragma warning disable IDE0039 // Use local function instead of lambda expression

/// <summary>
/// Tests for the start-up behaviour of <see cref="ValueCalculation.Initialize"/> (calculations spec
/// §3.8). An empty destination is back-filled by replaying past source data - source-triggered, and
/// timer-triggered up to the last source record (data-bounded, like the aggregators; the host's
/// first <see cref="Calculation.Tick"/> extends the grid to "now"). Nothing is produced before
/// every source has a value; a non-empty destination resumes without regenerating already-completed
/// results.
/// </summary>
[TestClass]
public class ValueCalculationInitializeShould
{
	private static CalculationTriggerConfig SourceTriggered => new() { SourceTriggered = true };

	/// <summary>
	/// Checks that Initialize writes a result for each source record that existed before the
	/// calculation was attached.
	/// </summary>
	[TestMethod]
	public void BackFillEmptyDestinationFromExistingSourceData()
	{
		using var f = new CalculationFixture();
		var source = f.Flexible("src");
		var destination = f.Flexible("dst");

		// Seed the source before any calculation is attached, so the records are only picked up by
		// the Initialize-time back-fill, not by live notifications.
		source.AddOrUpdate(new TimeValue(f.At("6:00"), 10));
		source.AddOrUpdate(new TimeValue(f.At("7:00"), 20));
		source.AddOrUpdate(new TimeValue(f.At("8:00"), 30));

		CalculationInstruction instruction = (t, s) => s[source].Value;
		using var calculation = new ValueCalculation([source], destination, instruction, SourceTriggered);
		calculation.Initialize();

		Assert.AreEqual(10, destination.Get(f.At("6:00")).Value);
		Assert.AreEqual(20, destination.Get(f.At("7:00")).Value);
		Assert.AreEqual(30, destination.Get(f.At("8:00")).Value);
	}

	/// <summary>
	/// A timer-triggered calculation back-fills its timer grid on Initialize from the first
	/// existing source record up to the last one (data-bounded, so no wall clock is needed),
	/// reconstructing each grid point by carry-forward. Grid points after the last source record
	/// are left for the host's first <see cref="Calculation.Tick"/> to fill.
	/// </summary>
	[TestMethod]
	public void BackFillTimerGridFromExistingSourceDataUpToLastRecord()
	{
		using var f = new CalculationFixture();
		var source = f.Flexible("src");
		var destination = f.Flexible("dst");

		// Sparse source data seeded before Initialize; the timer grid between records is carry-forward
		source.AddOrUpdate(new TimeValue(f.At("6:00"), 10));
		source.AddOrUpdate(new TimeValue(f.At("9:00"), 20));

		CalculationInstruction instruction = (t, s) => s[source].Value;
		var triggers = new CalculationTriggerConfig
		{
			TimerInterval = Duration.Parse("PT1H")
		};
		using var calculation = new ValueCalculation([source], destination, instruction, triggers);
		calculation.Initialize();

		Assert.AreEqual(10, destination.Get(f.At("6:00")).Value);
		Assert.AreEqual(10, destination.Get(f.At("7:00")).Value);
		Assert.AreEqual(10, destination.Get(f.At("8:00")).Value);
		Assert.AreEqual(20, destination.Get(f.At("9:00")).Value);
		// The back-fill stops at the last source record; later grid points are the host's Tick job
		Assert.IsTrue(destination.Get(f.At("10:00")).IsEmpty);
	}

	/// <summary>
	/// With several sources, the start point is the latest of the sources' first-record times, so
	/// nothing is produced before every source has a value.
	/// </summary>
	[TestMethod]
	public void NotProduceBeforeEverySourceHasAValue()
	{
		using var f = new CalculationFixture();
		var a = f.Flexible("a");
		var b = f.Flexible("b");
		var destination = f.Flexible("dst");

		a.AddOrUpdate(new TimeValue(f.At("6:00"), 10));
		a.AddOrUpdate(new TimeValue(f.At("7:00"), 11));
		b.AddOrUpdate(new TimeValue(f.At("8:00"), 1));

		CalculationInstruction instruction = (t, s) => s[a].Value - s[b].Value;
		using var calculation = new ValueCalculation([a, b], destination, instruction, SourceTriggered);
		calculation.Initialize();

		Assert.IsTrue(destination.Get(f.At("6:00")).IsEmpty);
		Assert.IsTrue(destination.Get(f.At("7:00")).IsEmpty);
		Assert.AreEqual(10, destination.Get(f.At("8:00")).Value); // a carried forward (11) minus b (1)
	}

	/// <summary>
	/// A restart against a non-empty destination resumes without regenerating already-completed
	/// records: a manually altered completed record survives the second Initialize unchanged.
	/// </summary>
	[TestMethod]
	public void ResumeWithoutRegeneratingCompletedRecords()
	{
		using var f = new CalculationFixture();
		var source = f.Flexible("src");
		var destination = f.Flexible("dst");
		CalculationInstruction instruction = (t, s) => s[source].Value;

		using (var calculation1 = new ValueCalculation([source], destination, instruction, SourceTriggered))
		{
			calculation1.Initialize();
			source.AddOrUpdate(new TimeValue(f.At("6:00"), 10));
			source.AddOrUpdate(new TimeValue(f.At("7:00"), 20));
		}
		// Dispose simulates an application shutdown; the series keep their data.

		// Overwrite a completed record with a sentinel the calculation would never produce.
		destination.AddOrUpdate(new TimeValue(f.At("6:00"), 999));

		using var calculation2 = new ValueCalculation([source], destination, instruction, SourceTriggered);
		calculation2.Initialize();

		// The completed record is preserved untouched (resume does not regenerate it).
		Assert.AreEqual(999, destination.Get(f.At("6:00")).Value);
	}

	/// <summary>
	/// Checks that the back-fill skips source records more than the destination's length before the
	/// latest source record.
	/// </summary>
	[TestMethod]
	public void NotBackFillBeyondDestinationLength()
	{
		using var f = new CalculationFixture();
		var source = f.Flexible("src");
		var destination = f.Flexible("dst", Duration.Parse("P1D"));
		source.AddOrUpdate(new TimeValue(f.At("6:00"), 10));
		source.AddOrUpdate(new TimeValue(f.At("1.12:00"), 20));
		source.AddOrUpdate(new TimeValue(f.At("2.06:00"), 30));
		CalculationInstruction instruction = (t, s) => s[source].Value;
		using var calculation = new ValueCalculation([source], destination, instruction, SourceTriggered);

		calculation.Initialize();

		// The horizon is one day before the latest source record at 2.06:00
		Assert.IsTrue(destination.Get(f.At("6:00")).IsEmpty);
		Assert.AreEqual(20, destination.Get(f.At("1.12:00")).Value);
		Assert.AreEqual(30, destination.Get(f.At("2.06:00")).Value);
	}

	/// <summary>
	/// Checks that the back-fill into a fixed destination writes the source-triggered and the timer
	/// results on the destination's grid, carrying source values forward to the timer ticks.
	/// </summary>
	[TestMethod]
	public void BackFillFixedDestinationOnGrid()
	{
		using var f = new CalculationFixture();
		var source = f.Fixed("src", Duration.Parse("PT1H"));
		var destination = f.Fixed("dst", Duration.Parse("PT30M"));
		source.AddOrUpdate(new TimeValue(f.At("6:00"), 10));
		source.AddOrUpdate(new TimeValue(f.At("7:00"), 20));
		source.AddOrUpdate(new TimeValue(f.At("8:00"), 30));
		CalculationInstruction instruction = (t, s) => s[source].Value;
		var triggers = new CalculationTriggerConfig
		{
			SourceTriggered = true,
			TimerInterval = Duration.Parse("PT30M"),
		};
		using var calculation = new ValueCalculation([source], destination, instruction, triggers);

		calculation.Initialize();

		// Source records on the hour, past timer ticks carry them forward onto the half hours
		var records = destination.GetRange(f.At("5:00"), f.At("9:00")).ToList();
		Assert.AreSequenceEqual(
			[f.At("6:00"), f.At("6:30"), f.At("7:00"), f.At("7:30"), f.At("8:00")],
			records.Select(r => r.Time));
		Assert.AreSequenceEqual([10.0, 10, 20, 20, 30], records.Select(r => r.Value));
	}
}
