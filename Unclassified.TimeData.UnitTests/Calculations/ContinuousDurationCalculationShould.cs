using Unclassified.TimeData.Calculations;
using Unclassified.TimeData.Storage;

namespace Unclassified.TimeData.UnitTests.Calculations;

#pragma warning disable IDE0039 // Use local function instead of lambda expression

/// <summary>
/// Tests for the live episode behaviour of <see cref="ContinuousDurationCalculation"/> with no
/// coalescing delay (calculations spec §5, §6.2). A false-to-true change starts an episode and
/// emits a provisional, non-persisted running value; the ending change writes exactly one persisted
/// record with the elapsed seconds, stamped at the episode end. An unknown condition finalizes the
/// measured part as incomplete. The calculation deals in times, so source ratings, missing and
/// implausible source flags are ignored.
/// </summary>
[TestClass]
public class ContinuousDurationCalculationShould
{
	private static readonly TimeSpan maxDowntime = TimeSpan.FromMinutes(1);

	private static CalculationTriggerConfig SourceTriggered => new() { SourceTriggered = true };

	private static ContinuousDurationCalculation Create(
		FileFlexibleTimeSeries source,
		FlexibleTimeSeries destination,
		CalculationInstruction instruction,
		CapturingLogger? logger = null)
	{
		return new([source], destination, instruction, SourceTriggered, logger)
		{
			MaxContinuousDowntime = maxDowntime,
		};
	}

	/// <summary>
	/// A false-to-true change starts an episode and emits a provisional running value of 0 at the
	/// start time, delivered through the destination but not persisted.
	/// </summary>
	[TestMethod]
	public void StartEpisodeEmittingProvisionalRunningZero()
	{
		using var f = new CalculationFixture();
		var source = f.Flexible("src");
		var destination = f.Flexible("dst");
		f.Capture(destination);
		CalculationInstruction instruction = (t, s) => s[source].Value;
		using var calculation = Create(source, destination, instruction);
		calculation.Initialize();

		source.AddOrUpdate(new TimeValue(f.At("6:00"), 1)); // true

		Assert.HasCount(1, f.Emitted);
		var running = f.Emitted[0];
		Assert.AreEqual(f.At("6:00"), running.Time);
		Assert.AreEqual(0, running.Value);
		Assert.IsTrue(running.IsProvisional);
		// The running value is not persisted to the destination.
		Assert.IsTrue(destination.Get(f.At("6:00")).IsEmpty);
	}

	/// <summary>
	/// Checks that an ending episode writes one final record with the elapsed seconds at the end
	/// time, and nothing at its start time.
	/// </summary>
	[TestMethod]
	public void WriteDurationRecordStampedAtEpisodeEnd()
	{
		using var f = new CalculationFixture();
		var source = f.Flexible("src");
		var destination = f.Flexible("dst");
		CalculationInstruction instruction = (t, s) => s[source].Value;
		using var calculation = Create(source, destination, instruction);
		calculation.Initialize();

		source.AddOrUpdate(new TimeValue(f.At("6:00"), 0)); // false: a known start (not first-observed-true)
		source.AddOrUpdate(new TimeValue(f.At("6:10"), 1)); // true, episode starts
		source.AddOrUpdate(new TimeValue(f.At("6:20"), 0)); // false, episode ends

		var record = destination.Get(f.At("6:20"));
		Assert.AreEqual(600, record.Value); // (6:20 - 6:10) = 600 seconds
		Assert.IsFalse(record.IsIncomplete);
		Assert.IsFalse(record.IsProvisional);
		// Nothing was persisted at the start time.
		Assert.IsTrue(destination.Get(f.At("6:10")).IsEmpty);
	}

	/// <summary>
	/// Checks that a <see cref="MemoryFlexibleTimeSeries"/> destination stores only the final
	/// episode record, while the running value is emitted but not stored.
	/// </summary>
	[TestMethod]
	public void WriteDurationRecordIntoInMemoryDestination()
	{
		using var f = new CalculationFixture();
		var source = f.Flexible("src");
		using var destination = new MemoryFlexibleTimeSeries(
			"dst",
			new TimeSeriesConfig
			{
				Interval = Duration.Parse("P1D"),
				Length = Duration.Parse("P7D"),
			});
		f.Capture(destination);
		CalculationInstruction instruction = (t, s) => s[source].Value;
		using var calculation = Create(source, destination, instruction);
		calculation.Initialize();

		source.AddOrUpdate(new TimeValue(f.At("6:00"), 0)); // false
		source.AddOrUpdate(new TimeValue(f.At("6:10"), 1)); // true, episode starts
		source.AddOrUpdate(new TimeValue(f.At("6:20"), 0)); // false, episode ends

		var record = destination.Get(f.At("6:20"));
		Assert.AreEqual(600, record.Value);
		Assert.IsFalse(record.IsProvisional);
		// The running value at the start was emitted, but not stored.
		Assert.Contains(r => !r.IsEmpty && r.IsProvisional && r.Time == f.At("6:10"), f.Emitted);
		Assert.IsTrue(destination.Get(f.At("6:10")).IsEmpty);
		TestHelper.AssertRecords(
			[new TimeValue(f.At("6:20"), 600)],
			destination.GetRange(f.At("5:00"), f.At("7:00")).ToList());
	}

	/// <summary>
	/// Checks that nothing is stored in the destination while the condition stays true.
	/// </summary>
	[TestMethod]
	public void NotPersistWhileConditionStaysTrue()
	{
		using var f = new CalculationFixture();
		var source = f.Flexible("src");
		var destination = f.Flexible("dst");
		CalculationInstruction instruction = (t, s) => s[source].Value;
		using var calculation = Create(source, destination, instruction);
		calculation.Initialize();

		source.AddOrUpdate(new TimeValue(f.At("6:00"), 1)); // true
		source.AddOrUpdate(new TimeValue(f.At("6:05"), 1)); // still true

		Assert.IsEmpty(destination.GetRange(f.At("5:00"), f.At("7:00")));
	}

	/// <summary>
	/// Checks that another true record revokes the previous running value and emits a new one with
	/// the grown elapsed seconds, without storing either.
	/// </summary>
	[TestMethod]
	public void ReEmitAndRevokeRunningValueWhileTrue()
	{
		using var f = new CalculationFixture();
		var source = f.Flexible("src");
		var destination = f.Flexible("dst");
		f.Capture(destination);
		CalculationInstruction instruction = (t, s) => s[source].Value;
		using var calculation = Create(source, destination, instruction);
		calculation.Initialize();

		source.AddOrUpdate(new TimeValue(f.At("6:00"), 1)); // running 0 at 6:00
		source.AddOrUpdate(new TimeValue(f.At("6:05"), 1)); // revoke 6:00, emit running 300 at 6:05

		// First emission is the running 0.
		Assert.AreEqual(0, f.Emitted[0].Value);
		Assert.IsTrue(f.Emitted[0].IsProvisional);
		// The previous running value is revoked (an empty record at its time).
		Assert.Contains(r => r.IsEmpty && r.Time == f.At("6:00"), f.Emitted);
		// The latest running value reflects the grown elapsed seconds.
		var refreshed = f.Emitted.Last(r => !r.IsEmpty);
		Assert.AreEqual(f.At("6:05"), refreshed.Time);
		Assert.AreEqual(300, refreshed.Value);
		Assert.IsTrue(refreshed.IsProvisional);
		// Still nothing persisted.
		Assert.IsTrue(destination.Get(f.At("6:00")).IsEmpty);
		Assert.IsTrue(destination.Get(f.At("6:05")).IsEmpty);
	}

	/// <summary>
	/// Zero is false; any non-zero finite number (including negative) is true. A leading false does
	/// nothing; the negative value starts the episode that the later false finalizes.
	/// </summary>
	[TestMethod]
	public void TreatZeroAsFalseAndNonZeroAsTrue()
	{
		using var f = new CalculationFixture();
		var source = f.Flexible("src");
		var destination = f.Flexible("dst");
		CalculationInstruction instruction = (t, s) => s[source].Value;
		using var calculation = Create(source, destination, instruction);
		calculation.Initialize();

		source.AddOrUpdate(new TimeValue(f.At("6:00"), 0));  // false, no episode
		source.AddOrUpdate(new TimeValue(f.At("6:10"), -3)); // non-zero -> true, episode starts
		source.AddOrUpdate(new TimeValue(f.At("6:20"), 0));  // false, episode ends

		Assert.IsTrue(destination.Get(f.At("6:00")).IsEmpty);
		Assert.AreEqual(600, destination.Get(f.At("6:20")).Value); // (6:20 - 6:10) = 600 seconds
	}

	/// <summary>
	/// Checks that an instruction returning no value ends the open episode with an Incomplete record
	/// of the measured seconds.
	/// </summary>
	[TestMethod]
	public void FinalizeIncompleteWhenConditionBecomesUnknown()
	{
		using var f = new CalculationFixture();
		var source = f.Flexible("src");
		var destination = f.Flexible("dst");
		// A negative value makes the instruction return "nothing" (unknown).
		CalculationInstruction instruction = (t, s) => s[source].Value < 0 ? (double?)null : s[source].Value;
		using var calculation = Create(source, destination, instruction);
		calculation.Initialize();

		source.AddOrUpdate(new TimeValue(f.At("6:00"), 0));  // false: a known start, so Incomplete can only come from the unknown
		source.AddOrUpdate(new TimeValue(f.At("6:10"), 1));  // true, episode starts
		source.AddOrUpdate(new TimeValue(f.At("6:20"), -1)); // unknown -> finalize incomplete

		var record = destination.Get(f.At("6:20"));
		Assert.AreEqual(600, record.Value);
		Assert.IsTrue(record.IsIncomplete);
	}

	/// <summary>
	/// Checks that a missing source record makes the condition unknown and ends the open episode
	/// with an Incomplete record.
	/// </summary>
	[TestMethod]
	public void TreatMissingSourceAsUnknown()
	{
		using var f = new CalculationFixture();
		var source = f.Flexible("src");
		var destination = f.Flexible("dst");
		CalculationInstruction instruction = (t, s) => s[source].Value;
		using var calculation = Create(source, destination, instruction);
		calculation.Initialize();

		source.AddOrUpdate(new TimeValue(f.At("6:00"), 0)); // false: a known start, so Incomplete can only come from the unknown
		source.AddOrUpdate(new TimeValue(f.At("6:10"), 1)); // true, episode starts
		source.AddOrUpdate(new TimeValue(f.At("6:20"), 0, TimeValueFlags.Missing)); // unknown

		var record = destination.Get(f.At("6:20"));
		Assert.AreEqual(600, record.Value);
		Assert.IsTrue(record.IsIncomplete);
	}

	/// <summary>
	/// Checks that a false or unknown condition without an open episode neither stores nor emits a
	/// record.
	/// </summary>
	[TestMethod]
	public void DoNothingWhenNoEpisodeAndConditionNotTrue()
	{
		using var f = new CalculationFixture();
		var source = f.Flexible("src");
		var destination = f.Flexible("dst");
		f.Capture(destination);
		CalculationInstruction instruction = (t, s) => s[source].Value < 0 ? (double?)null : s[source].Value;
		using var calculation = Create(source, destination, instruction);
		calculation.Initialize();

		source.AddOrUpdate(new TimeValue(f.At("6:00"), 0));  // false, no open episode
		source.AddOrUpdate(new TimeValue(f.At("6:10"), -1)); // unknown, no open episode

		Assert.IsEmpty(destination.GetRange(f.At("5:00"), f.At("7:00")));
		Assert.IsEmpty(f.Emitted);
	}

	/// <summary>
	/// The duration calculation deals in times, not values, so it ignores source ratings and the
	/// implausible flag: a stored record carries neither even when the source did.
	/// </summary>
	[TestMethod]
	public void IgnoreSourceRatingsAndImplausible()
	{
		using var f = new CalculationFixture();
		var source = f.Flexible("src");
		var destination = f.Flexible("dst");
		CalculationInstruction instruction = (t, s) => s[source].Value;
		using var calculation = Create(source, destination, instruction);
		calculation.Initialize();

		source.AddOrUpdate(new TimeValue(f.At("6:00"), 1, TimeValueFlags.Error | TimeValueFlags.Implausible)); // true
		source.AddOrUpdate(new TimeValue(f.At("6:10"), 0)); // false, episode ends

		var record = destination.Get(f.At("6:10"));
		Assert.AreEqual(600, record.Value);
		Assert.AreEqual(TimeValueFlags.Unrated, record.Rating);
		Assert.IsFalse(record.IsImplausible);
	}

	/// <summary>
	/// Checks that an instruction that throws logs a warning and ends the open episode with an
	/// Incomplete record.
	/// </summary>
	[TestMethod]
	public void LogWarningAndFinalizeIncompleteWhenInstructionFails()
	{
		using var f = new CalculationFixture();
		var source = f.Flexible("src");
		var destination = f.Flexible("dst");
		var logger = new CapturingLogger();
		CalculationInstruction instruction = (t, s) =>
			s[source].Value < 0 ? throw new InvalidOperationException("boom") : s[source].Value;
		using var calculation = Create(source, destination, instruction, logger);
		calculation.Initialize();

		source.AddOrUpdate(new TimeValue(f.At("6:00"), 0));  // false: a known start, so Incomplete can only come from the failure
		source.AddOrUpdate(new TimeValue(f.At("6:10"), 1));  // true, episode starts
		source.AddOrUpdate(new TimeValue(f.At("6:20"), -1)); // throws -> unknown -> finalize incomplete

		var record = destination.Get(f.At("6:20"));
		Assert.AreEqual(600, record.Value);
		Assert.IsTrue(record.IsIncomplete);
		Assert.IsTrue(logger.HasWarning);
	}
}
