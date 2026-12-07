using Unclassified.TimeData.Calculations;
using Unclassified.TimeData.Storage;

namespace Unclassified.TimeData.UnitTests.Calculations;

#pragma warning disable IDE0039 // Use local function instead of lambda expression

/// <summary>
/// Tests for how a calculation buffers its destination notifications (calculations spec §3.11),
/// exercised through <see cref="ValueCalculation"/>.
/// </summary>
/// <remarks>
/// A source delivers a buffered batch when its <see cref="TimeSeries.BufferRecordAddedEvent"/> is
/// turned off with more than one record buffered: it raises
/// <see cref="TimeSeries.BufferedRecordsStart"/>, the records and
/// <see cref="TimeSeries.BufferedRecordsEnd"/> synchronously. A handler that the test adds to a
/// source after <c>Initialize</c> runs after the calculation's own handler for each record.
/// </remarks>
[TestClass]
public class ValueCalculationBufferingShould
{
	private static CalculationTriggerConfig SourceTriggered => new() { SourceTriggered = true };

	/// <summary>
	/// Checks that the results of a buffered source batch are delivered in one destination batch
	/// after the whole source batch.
	/// </summary>
	[TestMethod]
	public void HoldDestinationNotificationsUntilSourceBatchEnds()
	{
		using var f = new CalculationFixture();
		var source = f.Flexible("src");
		var destination = f.Flexible("dst");
		CalculationInstruction instruction = (t, s) => s[source].Value;
		using var calculation = new ValueCalculation([source], destination, instruction, SourceTriggered);
		calculation.Initialize();
		var recorder = new BatchRecorder(destination);
		int sourceRecordsDelivered = 0;
		source.RecordAdded += (sender, args) => sourceRecordsDelivered++;
		var sourceRecordsDeliveredPerResult = new List<int>();
		destination.RecordAdded += (sender, args) => sourceRecordsDeliveredPerResult.Add(sourceRecordsDelivered);
		source.BufferRecordAddedEvent = true;
		source.AddOrUpdate(new TimeValue(f.At("6:00"), 10));
		source.AddOrUpdate(new TimeValue(f.At("7:00"), 20));
		source.AddOrUpdate(new TimeValue(f.At("8:00"), 30));

		source.BufferRecordAddedEvent = false;

		// Every result is processed but delivered only after the whole source batch
		Assert.AreSequenceEqual([3, 3, 3], sourceRecordsDeliveredPerResult);
		Assert.AreEqual(1, recorder.BatchCount);
	}

	/// <summary>
	/// Checks that a source batch ending within the batch of another source delivers no result until
	/// the outer batch ends too.
	/// </summary>
	[TestMethod]
	public void KeepDestinationBufferedUntilLastSourceBatchEnds()
	{
		using var f = new CalculationFixture();
		var a = f.Flexible("a");
		var b = f.Flexible("b");
		var destination = f.Flexible("dst");
		CalculationInstruction instruction = (t, s) => s[a].Value + s[b].Value;
		using var calculation = new ValueCalculation([a, b], destination, instruction, SourceTriggered);
		calculation.Initialize();
		int resultsDelivered = 0;
		destination.RecordAdded += (sender, args) => resultsDelivered++;
		int resultsDeliveredBeforeBatchOfAEnds = -1;
		bool isBatchOfBDelivered = false;
		a.RecordAdded += (sender, args) =>
		{
			if (!isBatchOfBDelivered)
			{
				// The batch of b starts and ends within the batch of a
				isBatchOfBDelivered = true;
				b.BufferRecordAddedEvent = false;
			}
			else
			{
				resultsDeliveredBeforeBatchOfAEnds = resultsDelivered;
			}
		};
		b.BufferRecordAddedEvent = true;
		b.AddOrUpdate(new TimeValue(f.At("6:00"), 1));
		b.AddOrUpdate(new TimeValue(f.At("6:30"), 2));
		a.BufferRecordAddedEvent = true;
		a.AddOrUpdate(new TimeValue(f.At("6:00"), 10));
		a.AddOrUpdate(new TimeValue(f.At("7:00"), 20));

		a.BufferRecordAddedEvent = false;

		Assert.AreEqual(0, resultsDeliveredBeforeBatchOfAEnds);
		// 6:00, 6:30 and 7:00
		Assert.AreEqual(3, resultsDelivered);
	}

	/// <summary>
	/// Checks that a Recalculate during the delivery of a source batch leaves the destination
	/// unbuffered, so a later result is delivered right away.
	/// </summary>
	[TestMethod]
	public void NotLeaveDestinationBufferedAfterRecalculateDuringSourceBatch()
	{
		using var f = new CalculationFixture();
		var source = f.Flexible("src");
		var destination = f.Flexible("dst");
		CalculationInstruction instruction = (t, s) => s[source].Value;
		using var calculation = new ValueCalculation([source], destination, instruction, SourceTriggered);
		calculation.Initialize();
		bool isRecalculated = false;
		source.RecordAdded += (sender, args) =>
		{
			if (!isRecalculated)
			{
				// As if the host recalculated on another thread while the batch is delivered;
				// Recalculate unsubscribes and subscribes again between two records of the batch
				isRecalculated = true;
				calculation.Recalculate(f.At("6:00"));
			}
		};
		source.BufferRecordAddedEvent = true;
		source.AddOrUpdate(new TimeValue(f.At("6:00"), 10));
		source.AddOrUpdate(new TimeValue(f.At("7:00"), 20));
		source.BufferRecordAddedEvent = false;
		int resultsDelivered = 0;
		destination.RecordAdded += (sender, args) => resultsDelivered++;

		source.AddOrUpdate(new TimeValue(f.At("8:00"), 30));

		Assert.IsFalse(destination.BufferRecordAddedEvent);
		Assert.AreEqual(1, resultsDelivered);
	}

	/// <summary>
	/// Checks that the back-fill in Initialize delivers all its results in a single destination
	/// batch.
	/// </summary>
	[TestMethod]
	public void FlushBackFillNotificationsOnce()
	{
		using var f = new CalculationFixture();
		var source = f.Flexible("src");
		var destination = f.Flexible("dst");
		source.AddOrUpdate(new TimeValue(f.At("6:00"), 10));
		source.AddOrUpdate(new TimeValue(f.At("7:00"), 20));
		source.AddOrUpdate(new TimeValue(f.At("8:00"), 30));
		CalculationInstruction instruction = (t, s) => s[source].Value;
		using var calculation = new ValueCalculation([source], destination, instruction, SourceTriggered);
		var recorder = new BatchRecorder(destination);

		calculation.Initialize();

		Assert.AreEqual(1, recorder.BatchCount);
		Assert.AreEqual(3, recorder.RecordCount);
		Assert.AreEqual(0, recorder.RecordsOutsideBatchCount);
	}

	/// <summary>
	/// Checks that Recalculate delivers all its results in a single destination batch.
	/// </summary>
	[TestMethod]
	public void FlushRecalculateNotificationsOnce()
	{
		using var f = new CalculationFixture();
		var source = f.Flexible("src");
		var destination = f.Flexible("dst");
		source.AddOrUpdate(new TimeValue(f.At("6:00"), 10));
		source.AddOrUpdate(new TimeValue(f.At("7:00"), 20));
		source.AddOrUpdate(new TimeValue(f.At("8:00"), 30));
		CalculationInstruction instruction = (t, s) => s[source].Value;
		using var calculation = new ValueCalculation([source], destination, instruction, SourceTriggered);
		calculation.Initialize();
		var recorder = new BatchRecorder(destination);

		calculation.Recalculate(f.At("6:00"));

		Assert.AreEqual(1, recorder.BatchCount);
		Assert.AreEqual(3, recorder.RecordCount);
		Assert.AreEqual(0, recorder.RecordsOutsideBatchCount);
	}

	/// <summary>
	/// Counts the batches a series delivers and the records it delivers inside and outside of them.
	/// </summary>
	private sealed class BatchRecorder
	{
		private bool isInBatch;

		public BatchRecorder(TimeSeries series)
		{
			series.BufferedRecordsStart += (sender, args) =>
			{
				BatchCount++;
				isInBatch = true;
			};
			series.BufferedRecordsEnd += (sender, args) => isInBatch = false;
			series.RecordAdded += (sender, args) =>
			{
				RecordCount++;
				if (!isInBatch)
					RecordsOutsideBatchCount++;
			};
		}

		public int BatchCount { get; private set; }

		public int RecordCount { get; private set; }

		public int RecordsOutsideBatchCount { get; private set; }
	}
}
