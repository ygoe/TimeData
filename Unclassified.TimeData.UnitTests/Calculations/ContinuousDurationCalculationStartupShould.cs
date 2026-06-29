using Unclassified.TimeData.Calculations;
using Unclassified.TimeData.Storage;
using Unclassified.TimeData.UnitTests.Helpers;

namespace Unclassified.TimeData.UnitTests.Calculations;

#pragma warning disable IDE0039 // Use local function instead of lambda expression

/// <summary>
/// Tests for the start-up and clean-shutdown behaviour of <see cref="ContinuousDurationCalculation"/>
/// (calculations spec §5.7). Clean shutdown (in <c>Dispose</c>) writes a single provisional
/// checkpoint; start-up resumes from the latest record. Covered here are the deterministic
/// branches: the checkpoint contents, resuming from a final record with the first evaluation
/// already true, and reconstructing an episode from an empty destination (including the
/// first-observed-true edge). The wall-clock-dependent downtime-threshold rows are listed in
/// calculations-missing-tests.md.
/// </summary>
[TestClass]
public class ContinuousDurationCalculationStartupShould
{
	private static readonly Duration maxDowntime = Duration.FromMinutes(1);

	private static CalculationTriggerConfig SourceTriggered => new() { SourceTriggered = true };

	/// <summary>
	/// Returns the current UTC time truncated to whole seconds, so record times round-trip exactly
	/// through the millisecond storage resolution.
	/// </summary>
	private static DateTime NowToSecond()
	{
		long ticks = DateTime.UtcNow.Ticks;
		return new DateTime(ticks - (ticks % TimeSpan.TicksPerSecond), DateTimeKind.Utc);
	}

	private static ContinuousDurationCalculation Create(
		FileFlexibleTimeSeries source,
		FileFlexibleTimeSeries destination,
		CalculationInstruction instruction)
	{
		return new([source], destination, instruction, SourceTriggered)
		{
			MaxContinuousDowntime = maxDowntime,
		};
	}

	/// <summary>
	/// Clean shutdown with an open episode persists one checkpoint record carrying the
	/// <see cref="TimeValueFlags.Provisional"/> flag and the current running seconds (zero or more).
	/// </summary>
	[TestMethod]
	public void WriteProvisionalCheckpointOnDisposeWithOpenEpisode()
	{
		using var f = new CalculationFixture();
		var source = f.Flexible("src");
		var destination = f.Flexible("dst");
		var now = NowToSecond();
		CalculationInstruction instruction = (t, s) => s[source].Value;
		var calculation = Create(source, destination, instruction);
		calculation.Initialize();

		source.AddOrUpdate(new TimeValue(now.AddMinutes(-5), 1)); // true, episode open

		calculation.Dispose();

		var records = destination.GetRange(now.AddMinutes(-10), now.AddMinutes(10)).ToList();
		Assert.AreEqual(1, records.Count);
		Assert.IsTrue(records[0].IsProvisional);
		Assert.IsTrue(records[0].Value >= 0);
	}

	/// <summary>
	/// Clean shutdown while the condition is false persists a checkpoint with value -1, marking
	/// that no episode was open.
	/// </summary>
	[TestMethod]
	public void WriteCheckpointMinusOneOnDisposeWhenConditionFalse()
	{
		using var f = new CalculationFixture();
		var source = f.Flexible("src");
		var destination = f.Flexible("dst");
		var now = NowToSecond();
		CalculationInstruction instruction = (t, s) => s[source].Value;
		var calculation = Create(source, destination, instruction);
		calculation.Initialize();

		source.AddOrUpdate(new TimeValue(now.AddMinutes(-5), 0)); // false, no episode

		calculation.Dispose();

		var records = destination.GetRange(now.AddMinutes(-10), now.AddMinutes(10)).ToList();
		Assert.AreEqual(1, records.Count);
		Assert.AreEqual(-1, records[0].Value);
		Assert.IsTrue(records[0].IsProvisional);
	}

	/// <summary>
	/// When the latest destination record is a final (not a provisional checkpoint), start-up
	/// resumes from it and goes live; if the condition is already true on the first live
	/// evaluation, the new episode is marked incomplete because its real start is unknown.
	/// </summary>
	[TestMethod]
	public void MarkEpisodeIncompleteWhenResumingFromFinalAndAlreadyTrue()
	{
		using var f = new CalculationFixture();
		var source = f.Flexible("src");
		var destination = f.Flexible("dst");
		var now = NowToSecond();

		// A previous, completed episode's final record (not a checkpoint: no Provisional flag).
		destination.AddOrUpdate(new TimeValue(now.AddMinutes(-10), 600));
		// The current source value makes the condition true at the first live evaluation.
		source.AddOrUpdate(new TimeValue(now.AddMinutes(-2), 1));

		f.Capture(destination);
		CalculationInstruction instruction = (t, s) => s[source].Value;
		using var calculation = Create(source, destination, instruction);
		calculation.Initialize();

		var running = f.Emitted.Last(r => !r.IsEmpty);
		Assert.AreEqual(0, running.Value);
		Assert.IsTrue(running.IsProvisional);
		Assert.IsTrue(running.IsIncomplete);
	}

	/// <summary>
	/// An empty destination is reconstructed from source history: a completed episode whose start
	/// is known (a false reading precedes it) yields a final record at its end with the elapsed
	/// seconds and no incomplete flag.
	/// </summary>
	[TestMethod]
	public void ReconstructCompletedEpisodeFromEmptyDestination()
	{
		using var f = new CalculationFixture();
		var source = f.Flexible("src");
		var destination = f.Flexible("dst");
		var now = NowToSecond();
		var beforeStart = now.AddMinutes(-15);
		var start = now.AddMinutes(-10);
		var end = now.AddMinutes(-5);

		source.AddOrUpdate(new TimeValue(beforeStart, 0)); // false: the start is known
		source.AddOrUpdate(new TimeValue(start, 1));       // true
		source.AddOrUpdate(new TimeValue(end, 0));         // false: episode ends

		CalculationInstruction instruction = (t, s) => s[source].Value;
		using var calculation = Create(source, destination, instruction);
		calculation.Initialize();

		var record = destination.Get(end);
		Assert.AreEqual(300, record.Value); // (end - start) = 300 seconds
		Assert.IsFalse(record.IsIncomplete);
	}

	/// <summary>
	/// During reconstruction, if the earliest readable condition is already true the real start
	/// predates the data, so the episode's final record is marked incomplete.
	/// </summary>
	[TestMethod]
	public void MarkReconstructedEpisodeIncompleteWhenFirstObservedTrue()
	{
		using var f = new CalculationFixture();
		var source = f.Flexible("src");
		var destination = f.Flexible("dst");
		var now = NowToSecond();
		var start = now.AddMinutes(-10);
		var end = now.AddMinutes(-5);

		source.AddOrUpdate(new TimeValue(start, 1)); // earliest readable is already true
		source.AddOrUpdate(new TimeValue(end, 0));   // false: episode ends

		CalculationInstruction instruction = (t, s) => s[source].Value;
		using var calculation = Create(source, destination, instruction);
		calculation.Initialize();

		var record = destination.Get(end);
		Assert.AreEqual(300, record.Value);
		Assert.IsTrue(record.IsIncomplete);
	}
}
