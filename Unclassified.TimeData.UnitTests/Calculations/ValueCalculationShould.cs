using Unclassified.TimeData.Calculations;

namespace Unclassified.TimeData.UnitTests.Calculations;

#pragma warning disable IDE0039 // Use local function instead of lambda expression

/// <summary>
/// Tests for the live, source-triggered behaviour of <see cref="ValueCalculation"/> with no
/// coalescing delay (calculations spec §4, §3.2, §3.3, §3.10, §3.12, §3.7). Each source record
/// produces one result, stamped at the record's time, computed by the host instruction over a
/// carry-forward snapshot of every source. Instruction "nothing"/failures write no record; missing
/// sources mark the result missing without calling the instruction; quality flags are derived from
/// the sources.
/// </summary>
[TestClass]
public class ValueCalculationShould
{
	private static CalculationTriggerConfig SourceTriggered => new() { SourceTriggered = true };

	/// <summary>
	/// Checks that a source record produces the instruction's result at the record's time.
	/// </summary>
	[TestMethod]
	public void ProduceResultStampedAtSourceRecordTime()
	{
		using var f = new CalculationFixture();
		var source = f.Flexible("src");
		var destination = f.Flexible("dst");
		CalculationInstruction instruction = (t, s) => s[source].Value * 2;
		using var calculation = new ValueCalculation([source], destination, instruction, SourceTriggered);
		calculation.Initialize();

		source.AddOrUpdate(new TimeValue(f.At("6:00"), 10));

		var record = destination.Get(f.At("6:00"));
		Assert.AreEqual(20, record.Value);
		Assert.AreEqual(f.At("6:00"), record.Time); // should not be needed after a direct TimeSeries.Get
	}

	/// <summary>
	/// Checks that an instruction returning null writes no record.
	/// </summary>
	[TestMethod]
	public void WriteNothingWhenInstructionReturnsNull()
	{
		using var f = new CalculationFixture();
		var source = f.Flexible("src");
		var destination = f.Flexible("dst");
		CalculationInstruction instruction = (t, s) => null;
		using var calculation = new ValueCalculation([source], destination, instruction, SourceTriggered);
		calculation.Initialize();

		source.AddOrUpdate(new TimeValue(f.At("6:00"), 10));

		Assert.IsTrue(destination.Get(f.At("6:00")).IsEmpty);
	}

	/// <summary>
	/// Checks that a missing source record produces a Missing result without calling the
	/// instruction.
	/// </summary>
	[TestMethod]
	public void MarkResultMissingWithoutCallingInstructionWhenSourceMissing()
	{
		using var f = new CalculationFixture();
		var source = f.Flexible("src");
		var destination = f.Flexible("dst");
		int callCount = 0;
		CalculationInstruction instruction = (t, s) =>
		{
			callCount++;
			return s[source].Value;
		};
		using var calculation = new ValueCalculation([source], destination, instruction, SourceTriggered);
		calculation.Initialize();

		// A normal record establishes the start point and produces one result.
		source.AddOrUpdate(new TimeValue(f.At("5:00"), 10));
		int callsBeforeMissing = callCount;

		// A missing source value yields a missing result and must not call the instruction.
		source.AddOrUpdate(new TimeValue(f.At("6:00"), 0, TimeValueFlags.Missing));

		Assert.IsTrue(destination.Get(f.At("6:00")).IsMissing);
		Assert.AreEqual(callsBeforeMissing, callCount);
	}

	/// <summary>
	/// Checks that an instruction that throws or returns NaN or infinity writes no record and logs a
	/// warning.
	/// </summary>
	[TestMethod]
	[DataRow("throw")]
	[DataRow("NaN")]
	[DataRow("Infinity")]
	public void WriteNothingAndLogWarningWhenInstructionFails(string failure)
	{
		using var f = new CalculationFixture();
		var source = f.Flexible("src");
		var destination = f.Flexible("dst");
		var logger = new CapturingLogger();
		CalculationInstruction instruction = (t, s) =>
			s[source].Value < 0 ? Fail(failure) : s[source].Value;
		using var calculation = new ValueCalculation([source], destination, instruction, SourceTriggered, logger);
		calculation.Initialize();
		source.AddOrUpdate(new TimeValue(f.At("5:00"), 10));

		source.AddOrUpdate(new TimeValue(f.At("6:00"), -1));

		Assert.IsTrue(destination.Get(f.At("6:00")).IsEmpty);
		Assert.IsTrue(logger.HasWarning);
	}

	/// <summary>
	/// Checks that the next source record after an instruction failure produces its result.
	/// </summary>
	[TestMethod]
	public void ProduceNextResultAfterInstructionFailure()
	{
		using var f = new CalculationFixture();
		var source = f.Flexible("src");
		var destination = f.Flexible("dst");
		CalculationInstruction instruction = (t, s) =>
			s[source].Value < 0 ? throw new InvalidOperationException("boom") : s[source].Value;
		using var calculation = new ValueCalculation([source], destination, instruction, SourceTriggered);
		calculation.Initialize();
		source.AddOrUpdate(new TimeValue(f.At("6:00"), -1));

		source.AddOrUpdate(new TimeValue(f.At("7:00"), 30));

		Assert.AreEqual(30, destination.Get(f.At("7:00")).Value);
	}

	/// <summary>
	/// Without a logger an instruction failure is handled silently: live processing is not crashed
	/// (the source add returns normally) and no record is written.
	/// </summary>
	[TestMethod]
	public void StaySilentOnInstructionFailureWithoutLogger()
	{
		using var f = new CalculationFixture();
		var source = f.Flexible("src");
		var destination = f.Flexible("dst");
		CalculationInstruction instruction = (t, s) =>
			s[source].Value < 0 ? throw new InvalidOperationException() : s[source].Value;
		using var calculation = new ValueCalculation([source], destination, instruction, SourceTriggered);
		calculation.Initialize();

		source.AddOrUpdate(new TimeValue(f.At("5:00"), 10));
		source.AddOrUpdate(new TimeValue(f.At("6:00"), -1));

		Assert.IsTrue(destination.Get(f.At("6:00")).IsEmpty);
	}

	/// <summary>
	/// The instruction sees each source's value as of the target time (carry-forward), and nothing
	/// is produced before every source has a value (the start point is the latest of the
	/// first-record times).
	/// </summary>
	[TestMethod]
	public void UseCarryForwardSnapshotForEachSource()
	{
		using var f = new CalculationFixture();
		var a = f.Flexible("a");
		var b = f.Flexible("b");
		var destination = f.Flexible("dst");
		CalculationInstruction instruction = (t, s) => s[a].Value - s[b].Value;
		using var calculation = new ValueCalculation([a, b], destination, instruction, SourceTriggered);
		calculation.Initialize();

		// Only a has a value: before the start point, nothing is produced.
		a.AddOrUpdate(new TimeValue(f.At("6:00"), 10));
		Assert.IsTrue(destination.Get(f.At("6:00")).IsEmpty);

		// b arrives: evaluate at 6:30 with a carried forward from 6:00 (10) and b = 3.
		b.AddOrUpdate(new TimeValue(f.At("6:30"), 3));
		Assert.AreEqual(7, destination.Get(f.At("6:30")).Value);
		Assert.IsTrue(destination.Get(f.At("6:00")).IsEmpty);
	}

	/// <summary>
	/// Checks that the result takes the worst rating of the sources.
	/// </summary>
	[TestMethod]
	public void PropagateWorstRatingFromSources()
	{
		using var f = new CalculationFixture();
		var a = f.Flexible("a");
		var b = f.Flexible("b");
		var destination = f.Flexible("dst");
		CalculationInstruction instruction = (t, s) => s[a].Value + s[b].Value;
		using var calculation = new ValueCalculation([a, b], destination, instruction, SourceTriggered);
		calculation.Initialize();

		a.AddOrUpdate(new TimeValue(f.At("6:00"), 10, TimeValueFlags.Good));
		b.AddOrUpdate(new TimeValue(f.At("6:00"), 5, TimeValueFlags.Error));

		var record = destination.Get(f.At("6:00"));
		Assert.AreEqual(15, record.Value);
		Assert.AreEqual(TimeValueFlags.Error, record.Rating);
	}

	/// <summary>
	/// Checks that the Provisional, Incomplete or Implausible flag of a source record is passed on
	/// to the result.
	/// </summary>
	[TestMethod]
	[DataRow(TimeValueFlags.Provisional)]
	[DataRow(TimeValueFlags.Incomplete)]
	[DataRow(TimeValueFlags.Implausible)]
	public void CarryFlagFromSource(TimeValueFlags flag)
	{
		using var f = new CalculationFixture();
		var source = f.Flexible("src");
		var destination = f.Flexible("dst");
		CalculationInstruction instruction = (t, s) => s[source].Value;
		using var calculation = new ValueCalculation([source], destination, instruction, SourceTriggered);
		calculation.Initialize();

		source.AddOrUpdate(new TimeValue(f.At("6:00"), 10, flag));

		var record = destination.Get(f.At("6:00"));
		Assert.AreEqual(10, record.Value);
		Assert.AreEqual(flag, record.Flags);
	}

	/// <summary>
	/// Checks that a final source record replacing a Provisional one at the same time recomputes
	/// the result without the Provisional flag.
	/// </summary>
	[TestMethod]
	public void DropProvisionalWhenSourceFinalizesSameMoment()
	{
		using var f = new CalculationFixture();
		var a = f.Flexible("a");
		var b = f.Flexible("b");
		var destination = f.Flexible("dst");
		CalculationInstruction instruction = (t, s) => s[a].Value + s[b].Value;
		using var calculation = new ValueCalculation([a, b], destination, instruction, SourceTriggered);
		calculation.Initialize();
		a.AddOrUpdate(new TimeValue(f.At("6:00"), 10, TimeValueFlags.Provisional));
		b.AddOrUpdate(new TimeValue(f.At("6:00"), 5));
		Assert.IsTrue(destination.Get(f.At("6:00")).IsProvisional);

		a.AddOrUpdate(new TimeValue(f.At("6:00"), 12));

		var record = destination.Get(f.At("6:00"));
		Assert.AreEqual(17, record.Value);
		Assert.IsFalse(record.IsProvisional);
	}

	/// <summary>
	/// Checks that a record of a coarser source carried forward to a finer source's moment
	/// contributes its flags to the result together with the finer record's flags.
	/// </summary>
	[TestMethod]
	public void CombineFlagsOfSourcesWithDifferentIntervals()
	{
		using var f = new CalculationFixture();
		var hourly = f.Fixed("hourly", Duration.Parse("PT1H"));
		var quarterHourly = f.Fixed("quarter", Duration.Parse("PT15M"));
		var destination = f.Flexible("dst");
		CalculationInstruction instruction = (t, s) => s[hourly].Value + s[quarterHourly].Value;
		using var calculation = new ValueCalculation([hourly, quarterHourly], destination, instruction, SourceTriggered);
		calculation.Initialize();
		hourly.AddOrUpdate(new TimeValue(f.At("6:00"), 10, TimeValueFlags.Warning | TimeValueFlags.Incomplete));
		quarterHourly.AddOrUpdate(new TimeValue(f.At("6:00"), 1, TimeValueFlags.Good));

		quarterHourly.AddOrUpdate(new TimeValue(f.At("6:15"), 2, TimeValueFlags.Error | TimeValueFlags.Provisional));

		// The hourly record is carried forward into the quarter-hourly moment with its flags
		var record = destination.Get(f.At("6:15"));
		Assert.AreEqual(12, record.Value);
		Assert.AreEqual(TimeValueFlags.Error | TimeValueFlags.Incomplete | TimeValueFlags.Provisional, record.Flags);
	}

	/// <summary>
	/// Checks that a source record added after Dispose produces no result.
	/// </summary>
	[TestMethod]
	public void StopProducingResultsAfterDispose()
	{
		using var f = new CalculationFixture();
		var source = f.Flexible("src");
		var destination = f.Flexible("dst");
		CalculationInstruction instruction = (t, s) => s[source].Value;
		var calculation = new ValueCalculation([source], destination, instruction, SourceTriggered);
		calculation.Initialize();

		source.AddOrUpdate(new TimeValue(f.At("6:00"), 10));
		Assert.AreEqual(10, destination.Get(f.At("6:00")).Value);

		calculation.Dispose();
		source.AddOrUpdate(new TimeValue(f.At("7:00"), 20));

		Assert.IsTrue(destination.Get(f.At("7:00")).IsEmpty);
	}

	/// <summary>
	/// A late record carrying a timestamp earlier than results already produced is processed
	/// (produces its own result) rather than dropped, without disturbing the unrelated later result
	/// (calculations spec §3.7).
	/// </summary>
	[TestMethod]
	public void ProduceResultForLateOutOfOrderRecord()
	{
		using var f = new CalculationFixture();
		var source = f.Flexible("src");
		var destination = f.Flexible("dst");
		CalculationInstruction instruction = (t, s) => s[source].Value;
		using var calculation = new ValueCalculation([source], destination, instruction, SourceTriggered);
		calculation.Initialize();

		source.AddOrUpdate(new TimeValue(f.At("6:00"), 10));
		source.AddOrUpdate(new TimeValue(f.At("8:00"), 30));
		source.AddOrUpdate(new TimeValue(f.At("7:00"), 20)); // late, earlier than the 8:00 result

		Assert.AreEqual(10, destination.Get(f.At("6:00")).Value);
		Assert.AreEqual(20, destination.Get(f.At("7:00")).Value);
		Assert.AreEqual(30, destination.Get(f.At("8:00")).Value);
	}

	/// <summary>
	/// A late record on one of several sources recomputes every affected moment forward by
	/// reconstructing all sources' values via carry-forward, not just the changed source. Here the
	/// late a@7:00 changes both the new 7:00 result and the existing 8:00 result (calculations spec
	/// §3.7).
	/// </summary>
	[TestMethod]
	public void RecomputeAllSourcesForwardOnLateRecord()
	{
		using var f = new CalculationFixture();
		var a = f.Flexible("a");
		var b = f.Flexible("b");
		var destination = f.Flexible("dst");
		CalculationInstruction instruction = (t, s) => s[a].Value - s[b].Value;
		using var calculation = new ValueCalculation([a, b], destination, instruction, SourceTriggered);
		calculation.Initialize();

		a.AddOrUpdate(new TimeValue(f.At("6:00"), 10)); // b missing -> nothing
		b.AddOrUpdate(new TimeValue(f.At("6:00"), 1));  // 6:00: 10 - 1 = 9
		b.AddOrUpdate(new TimeValue(f.At("8:00"), 2));  // 8:00: a(10) - b(2) = 8

		// Late a@7:00 recomputes from 7:00 forward, reconstructing both sources.
		a.AddOrUpdate(new TimeValue(f.At("7:00"), 100));

		Assert.AreEqual(9, destination.Get(f.At("6:00")).Value);   // before fromTime, unchanged
		Assert.AreEqual(99, destination.Get(f.At("7:00")).Value);  // a(100) - b(1, carried) = 99
		Assert.AreEqual(98, destination.Get(f.At("8:00")).Value);  // a(100, carried) - b(2) = 98
	}

	/// <summary>
	/// Fails the way an instruction can fail: by throwing, or by returning not-a-number or infinity.
	/// </summary>
	private static double Fail(string failure) => failure switch
	{
		"NaN" => double.NaN,
		"Infinity" => double.PositiveInfinity,
		_ => throw new InvalidOperationException("boom")
	};
}
