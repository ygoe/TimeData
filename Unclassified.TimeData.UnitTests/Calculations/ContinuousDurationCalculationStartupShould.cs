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
	private static readonly TimeSpan maxDowntime = TimeSpan.FromMinutes(1);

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

	/// <summary>
	/// A wall-clock restart downtime no longer than
	/// <see cref="ContinuousDurationCalculation.MaxContinuousDowntime"/> resumes the open episode
	/// and keeps counting continuously through the sleep. The downtime is measured from the
	/// host-provided <see cref="ContinuousDurationCalculation.InitializationTime"/> against the
	/// checkpoint, which is stamped at the shutdown moment because a <c>Tick</c> advanced the
	/// calculation there before <c>Dispose</c>. This exercises the previously wall-clock-dependent
	/// resume row deterministically.
	/// </summary>
	[TestMethod]
	public void ResumeContinuouslyWhenWallClockDowntimeWithinThreshold()
	{
		using var f = new CalculationFixture();
		var source = f.Flexible("src");
		var destination = f.Flexible("dst");
		var now = NowToSecond();
		CalculationInstruction instruction = (t, s) => s[source].Value;

		// Shutdown run: episode open since now-20; advance to the shutdown moment now-15, then dispose
		var shutdown = new ContinuousDurationCalculation([source], destination, instruction, SourceTriggered)
		{
			MaxContinuousDowntime = TimeSpan.FromMinutes(10),
		};
		shutdown.Initialize();
		source.AddOrUpdate(new TimeValue(now.AddMinutes(-20), 1)); // true, episode starts
		shutdown.Tick(now.AddMinutes(-15));                        // advance to the shutdown moment
		shutdown.Dispose();                                        // checkpoint at now-15, value 300

		// Restart run: downtime = (now-10) - (now-15) = 5 min <= 10 min -> resume
		using var restart = new ContinuousDurationCalculation([source], destination, instruction, SourceTriggered)
		{
			MaxContinuousDowntime = TimeSpan.FromMinutes(10),
			InitializationTime = now.AddMinutes(-10),
		};
		restart.Initialize();
		source.AddOrUpdate(new TimeValue(now.AddMinutes(-5), 0));  // false -> finalize

		var final = destination.Get(now.AddMinutes(-5));
		Assert.AreEqual(900, final.Value);   // now-5 minus now-20 = 15 min, including the 5-min sleep
		Assert.IsFalse(final.IsIncomplete);
		Assert.IsFalse(final.IsProvisional);
	}

	/// <summary>
	/// A wall-clock restart downtime longer than the threshold cannot be trusted as continuous: the
	/// open episode from the checkpoint is finalized as incomplete at the shutdown moment, and
	/// because the condition is still true a fresh episode opens whose real start is unknown (also
	/// incomplete). This exercises the previously wall-clock-dependent finalize row
	/// deterministically.
	/// </summary>
	[TestMethod]
	public void FinalizeIncompleteWhenWallClockDowntimeExceedsThreshold()
	{
		using var f = new CalculationFixture();
		var source = f.Flexible("src");
		var destination = f.Flexible("dst");
		var now = NowToSecond();
		CalculationInstruction instruction = (t, s) => s[source].Value;

		// Shutdown run: episode open since now-40; advance to the shutdown moment now-35, then dispose
		var shutdown = new ContinuousDurationCalculation([source], destination, instruction, SourceTriggered)
		{
			MaxContinuousDowntime = TimeSpan.FromMinutes(10),
		};
		shutdown.Initialize();
		source.AddOrUpdate(new TimeValue(now.AddMinutes(-40), 1)); // true, episode starts
		shutdown.Tick(now.AddMinutes(-35));                        // advance to the shutdown moment
		shutdown.Dispose();                                        // checkpoint at now-35, value 300

		// Restart run: downtime = (now-10) - (now-35) = 25 min > 10 min -> finalize incomplete + reopen
		using var restart = new ContinuousDurationCalculation([source], destination, instruction, SourceTriggered)
		{
			MaxContinuousDowntime = TimeSpan.FromMinutes(10),
			InitializationTime = now.AddMinutes(-10),
		};
		restart.Initialize();
		source.AddOrUpdate(new TimeValue(now.AddMinutes(-4), 0));  // false -> finalize the reopened episode

		// The old episode is finalized incomplete at the shutdown moment
		var oldFinal = destination.Get(now.AddMinutes(-35));
		Assert.AreEqual(300, oldFinal.Value);   // now-35 minus now-40 = 5 min
		Assert.IsTrue(oldFinal.IsIncomplete);
		Assert.IsFalse(oldFinal.IsProvisional);

		// The still-true condition reopens an episode whose real start is unknown -> incomplete
		var reopened = destination.Get(now.AddMinutes(-4));
		Assert.AreEqual(360, reopened.Value);   // now-4 minus now-10 = 6 min
		Assert.IsTrue(reopened.IsIncomplete);
	}
}
