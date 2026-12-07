using Unclassified.TimeData.Calculations;

namespace Unclassified.TimeData.UnitTests.Calculations;

#pragma warning disable IDE0039 // Use local function instead of lambda expression

/// <summary>
/// Tests for <see cref="ValueCalculation.Recalculate"/>, the host-invoked rewrite of past
/// destination data with the current instruction (calculations spec §3.9, §4.2). It clears
/// destination records from the given time forward and replays the trigger timeline, leaving
/// earlier records untouched; a slot that now returns "nothing" has its existing record deleted.
/// </summary>
[TestClass]
public class ValueCalculationRecalculateShould
{
	private static CalculationTriggerConfig SourceTriggered => new() { SourceTriggered = true };

	/// <summary>
	/// Recalculate rewrites destination records from the given time forward using the current
	/// instruction and leaves records before that time as they are. Stale records that resume left
	/// in place (because they came from a different instruction) are replaced only from the cut
	/// point on.
	/// </summary>
	[TestMethod]
	public void RewriteFromGivenTimeAndLeaveEarlierRecords()
	{
		using var f = new CalculationFixture();
		var source = f.Flexible("src");
		var destination = f.Flexible("dst");

		// Stale destination records, as if written by a previous, different instruction.
		destination.AddOrUpdate(new TimeValue(f.At("6:00"), 999));
		destination.AddOrUpdate(new TimeValue(f.At("7:00"), 999));
		destination.AddOrUpdate(new TimeValue(f.At("8:00"), 999));
		destination.AddOrUpdate(new TimeValue(f.At("9:00"), 999));

		// Source history feeding the current instruction.
		source.AddOrUpdate(new TimeValue(f.At("6:00"), 10));
		source.AddOrUpdate(new TimeValue(f.At("7:00"), 20));
		source.AddOrUpdate(new TimeValue(f.At("8:00"), 30));

		CalculationInstruction instruction = (t, s) => s[source].Value;
		using var calculation = new ValueCalculation([source], destination, instruction, SourceTriggered);
		calculation.Initialize();

		calculation.Recalculate(f.At("7:00"));

		Assert.AreEqual(999, destination.Get(f.At("6:00")).Value); // before the cut: untouched
		Assert.AreEqual(20, destination.Get(f.At("7:00")).Value);
		Assert.AreEqual(30, destination.Get(f.At("8:00")).Value);
		Assert.IsTrue(destination.Get(f.At("9:00")).IsEmpty); // no source anymore
	}

	/// <summary>
	/// On recalculation, a slot whose instruction now returns "nothing" has its existing record
	/// deleted rather than kept.
	/// </summary>
	[TestMethod]
	public void DeleteSlotsThatNowReturnNothing()
	{
		using var f = new CalculationFixture();
		var source = f.Flexible("src");
		var destination = f.Flexible("dst");

		destination.AddOrUpdate(new TimeValue(f.At("6:00"), 5));
		destination.AddOrUpdate(new TimeValue(f.At("7:00"), 5));
		destination.AddOrUpdate(new TimeValue(f.At("8:00"), 5));

		source.AddOrUpdate(new TimeValue(f.At("6:00"), 10));
		source.AddOrUpdate(new TimeValue(f.At("7:00"), 20));
		source.AddOrUpdate(new TimeValue(f.At("8:00"), 30));

		// The instruction yields "nothing" at 7:00.
		CalculationInstruction instruction = (t, s) => t == f.At("7:00") ? (double?)null : s[source].Value;
		using var calculation = new ValueCalculation([source], destination, instruction, SourceTriggered);
		calculation.Initialize();

		calculation.Recalculate(f.At("6:00"));

		Assert.AreEqual(10, destination.Get(f.At("6:00")).Value);
		Assert.IsTrue(destination.Get(f.At("7:00")).IsEmpty);
		Assert.AreEqual(30, destination.Get(f.At("8:00")).Value);
	}

	/// <summary>
	/// Checks that Recalculate leaves records more than the destination's length before the latest
	/// source record unchanged.
	/// </summary>
	[TestMethod]
	public void NotRewriteRecordsOlderThanDestinationLength()
	{
		using var f = new CalculationFixture();
		var source = f.Flexible("src");
		var destination = f.Flexible("dst", Duration.Parse("P1D"));
		destination.AddOrUpdate(new TimeValue(f.At("6:00"), 999));
		destination.AddOrUpdate(new TimeValue(f.At("2.06:00"), 999));
		source.AddOrUpdate(new TimeValue(f.At("6:00"), 10));
		source.AddOrUpdate(new TimeValue(f.At("2.06:00"), 30));
		CalculationInstruction instruction = (t, s) => s[source].Value;
		using var calculation = new ValueCalculation([source], destination, instruction, SourceTriggered);
		calculation.Initialize();

		calculation.Recalculate(f.At("6:00"));

		// Bounded by one day before the latest source record at 2.06:00
		Assert.AreEqual(999, destination.Get(f.At("6:00")).Value);
		Assert.AreEqual(30, destination.Get(f.At("2.06:00")).Value);
	}

	/// <summary>
	/// Checks that Recalculate does not recreate a record older than the destination's length that
	/// the host has deleted.
	/// </summary>
	[TestMethod]
	public void KeepOlderRecordsDeletedByHost()
	{
		using var f = new CalculationFixture();
		var source = f.Flexible("src");
		var destination = f.Flexible("dst", Duration.Parse("P1D"));
		destination.AddOrUpdate(new TimeValue(f.At("6:00"), 999));
		destination.AddOrUpdate(new TimeValue(f.At("2.06:00"), 999));
		source.AddOrUpdate(new TimeValue(f.At("6:00"), 10));
		source.AddOrUpdate(new TimeValue(f.At("2.06:00"), 30));
		CalculationInstruction instruction = (t, s) => s[source].Value;
		using var calculation = new ValueCalculation([source], destination, instruction, SourceTriggered);
		calculation.Initialize();
		// The severe case: the host removes stale data older than the destination length itself
		destination.AddOrUpdate(TimeValue.EmptyFor(f.At("6:00")));

		calculation.Recalculate(f.At("6:00"));

		Assert.IsTrue(destination.Get(f.At("6:00")).IsEmpty);
		Assert.AreEqual(30, destination.Get(f.At("2.06:00")).Value);
	}
}
