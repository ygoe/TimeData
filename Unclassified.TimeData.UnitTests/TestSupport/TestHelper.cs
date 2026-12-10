using Unclassified.TimeData.Storage;

namespace Unclassified.TimeData.UnitTests.TestSupport;

internal static class TestHelper
{
	/// <summary>
	/// UTC date used as the time anchor for tests.
	/// </summary>
	/// <remarks>
	/// The date is fixed so that results do not change from one day to the next. A test whose
	/// result depends on the current time therefore uses a <see cref="FixedTimeProvider"/> near
	/// this date, usually at <see cref="TestClockOffset"/> after it: the system clock would put the
	/// anchor outside the length of a series or an aggregator's <c>Initialize</c> replay.
	/// </remarks>
	public static DateTime TestAnchorDate { get; } = new(2024, 1, 10, 0, 0, 0, DateTimeKind.Utc);

	/// <summary>
	/// The time after <see cref="TestAnchorDate"/> at which the clocks of the test fixtures stand
	/// still.
	/// </summary>
	public static TimeSpan TestClockOffset { get; } = TimeSpan.FromHours(12);

	private static string? StepMessage(int index) => index >= 0 ? $"[step {index}]" : null;

	/// <summary>
	/// Asserts that the actual record matches the expected record in time, value, and flags,
	/// without min and max values.
	/// </summary>
	/// <param name="expectedRecord">The expected record.</param>
	/// <param name="actualRecord">The actual record.</param>
	/// <param name="index">The index of the record in the sequence, used for error messages.</param>
	public static void AssertRecord(TimeValue expectedRecord, TimeValue actualRecord, int index = -1)
	{
		string? msg = StepMessage(index);
		if (expectedRecord.IsEmpty)
		{
			Assert.IsTrue(actualRecord.IsEmpty, msg);
		}
		else
		{
			Assert.IsFalse(actualRecord.IsEmpty, msg);
			Assert.AreEqual(expectedRecord.Time, actualRecord.Time, msg);
			Assert.AreEqual(expectedRecord.Value, actualRecord.Value, msg);
			Assert.AreEqual(expectedRecord.Flags & ~TimeValueFlags.Local, actualRecord.Flags, msg);
		}
	}

	/// <summary>
	/// Asserts that the actual record matches the expected record in time, value, min and max
	/// values, and flags.
	/// </summary>
	/// <param name="expectedRecord">The expected record.</param>
	/// <param name="actualRecord">The actual record.</param>
	/// <param name="index">The index of the record in the sequence, used for error messages.</param>
	public static void AssertRecordWithMinMax(TimeValue expectedRecord, TimeValue actualRecord, int index = -1)
	{
		string? msg = StepMessage(index);
		if (expectedRecord.IsEmpty)
		{
			Assert.IsTrue(actualRecord.IsEmpty, msg);
		}
		else
		{
			Assert.IsFalse(actualRecord.IsEmpty, msg);
			Assert.AreEqual(expectedRecord.Time, actualRecord.Time, msg);
			Assert.AreEqual(expectedRecord.Value, actualRecord.Value, msg);
			Assert.AreEqual(expectedRecord.MinValue, actualRecord.MinValue, msg);
			Assert.AreEqual(expectedRecord.MaxValue, actualRecord.MaxValue, msg);
			Assert.AreEqual(expectedRecord.Flags & ~TimeValueFlags.Local, actualRecord.Flags, msg);
		}
	}

	/// <summary>
	/// Asserts that the actual record matches the expected record in value and flags, ignoring time.
	/// </summary>
	/// <param name="expectedRecord">The expected record.</param>
	/// <param name="actualRecord">The actual record.</param>
	/// <param name="index">The index of the record in the sequence, used for error messages.</param>
	public static void AssertRecordNoTime(TimeValue expectedRecord, TimeValue actualRecord, int index = -1)
	{
		string? msg = StepMessage(index);
		if (expectedRecord.IsEmpty)
		{
			Assert.IsTrue(actualRecord.IsEmpty, msg);
		}
		else
		{
			Assert.IsFalse(actualRecord.IsEmpty, msg);
			Assert.AreEqual(expectedRecord.Value, actualRecord.Value, msg);
			Assert.AreEqual(expectedRecord.Flags & ~TimeValueFlags.Local, actualRecord.Flags, msg);
		}
	}

	/// <summary>
	/// Asserts that the actual record matches the expected record in value, min and max values, and
	/// flags, ignoring time.
	/// </summary>
	/// <param name="expectedRecord">The expected record.</param>
	/// <param name="actualRecord">The actual record.</param>
	/// <param name="index">The index of the record in the sequence, used for error messages.</param>
	public static void AssertRecordWithMinMaxNoTime(TimeValue expectedRecord, TimeValue actualRecord, int index = -1)
	{
		string? msg = StepMessage(index);
		if (expectedRecord.IsEmpty)
		{
			Assert.IsTrue(actualRecord.IsEmpty, msg);
		}
		else
		{
			Assert.IsFalse(actualRecord.IsEmpty, msg);
			Assert.AreEqual(expectedRecord.Value, actualRecord.Value, msg);
			Assert.AreEqual(expectedRecord.MinValue, actualRecord.MinValue, msg);
			Assert.AreEqual(expectedRecord.MaxValue, actualRecord.MaxValue, msg);
			Assert.AreEqual(expectedRecord.Flags & ~TimeValueFlags.Local, actualRecord.Flags, msg);
		}
	}

	/// <summary>
	/// Asserts that two sequences of records are equal using <see cref="AssertRecord"/>.
	/// </summary>
	public static void AssertRecords(IEnumerable<TimeValue> expectedRecords, IEnumerable<TimeValue> actualRecords)
	{
		var expectedEnumerator = expectedRecords.GetEnumerator();
		var actualEnumerator = actualRecords.GetEnumerator();
		int index = 0;
		while (true)
		{
			bool expectedContinue = expectedEnumerator.MoveNext();
			bool actualContinue = actualEnumerator.MoveNext();
			if (expectedContinue != actualContinue)
				Assert.Fail("The sequences have different length. " + (expectedContinue ? "Expected more elements." : "More elements than expected."));
			if (!expectedContinue)
				break;
			AssertRecord(expectedEnumerator.Current, actualEnumerator.Current, index);
			index++;
		}
	}

	/// <summary>
	/// Asserts that two sequences of records are equal using <see cref="AssertRecordWithMinMax"/>.
	/// </summary>
	public static void AssertRecordsWithMinMax(IEnumerable<TimeValue> expectedRecords, IEnumerable<TimeValue> actualRecords)
	{
		var expectedEnumerator = expectedRecords.GetEnumerator();
		var actualEnumerator = actualRecords.GetEnumerator();
		int index = 0;
		while (true)
		{
			bool expectedContinue = expectedEnumerator.MoveNext();
			bool actualContinue = actualEnumerator.MoveNext();
			if (expectedContinue != actualContinue)
				Assert.Fail("The sequences have different length. " + (expectedContinue ? "Expected more elements." : "More elements than expected."));
			if (!expectedContinue)
				break;
			AssertRecordWithMinMax(expectedEnumerator.Current, actualEnumerator.Current, index);
			index++;
		}
	}

	/// <summary>
	/// Asserts that two sequences of records are equal using <see cref="AssertRecordNoTime"/>.
	/// </summary>
	public static void AssertRecordsNoTime(IEnumerable<TimeValue> expectedRecords, IEnumerable<TimeValue> actualRecords)
	{
		var expectedEnumerator = expectedRecords.GetEnumerator();
		var actualEnumerator = actualRecords.GetEnumerator();
		int index = 0;
		while (true)
		{
			bool expectedContinue = expectedEnumerator.MoveNext();
			bool actualContinue = actualEnumerator.MoveNext();
			if (expectedContinue != actualContinue)
				Assert.Fail("The sequences have different length. " + (expectedContinue ? "Expected more elements." : "More elements than expected."));
			if (!expectedContinue)
				break;
			AssertRecordNoTime(expectedEnumerator.Current, actualEnumerator.Current, index);
			index++;
		}
	}

	/// <summary>
	/// Asserts that two sequences of records are equal using <see cref="AssertRecordWithMinMaxNoTime"/>.
	/// </summary>
	public static void AssertRecordsWithMinMaxNoTime(IEnumerable<TimeValue> expectedRecords, IEnumerable<TimeValue> actualRecords)
	{
		var expectedEnumerator = expectedRecords.GetEnumerator();
		var actualEnumerator = actualRecords.GetEnumerator();
		int index = 0;
		while (true)
		{
			bool expectedContinue = expectedEnumerator.MoveNext();
			bool actualContinue = actualEnumerator.MoveNext();
			if (expectedContinue != actualContinue)
				Assert.Fail("The sequences have different length. " + (expectedContinue ? "Expected more elements." : "More elements than expected."));
			if (!expectedContinue)
				break;
			AssertRecordWithMinMaxNoTime(expectedEnumerator.Current, actualEnumerator.Current, index);
			index++;
		}
	}

	/// <summary>
	/// Asserts that every finished record of an aggregation level is the reduction of the input
	/// records in its interval.
	/// </summary>
	/// <param name="inputs">The series the level aggregates.</param>
	/// <param name="outputs">The fixed series the level writes.</param>
	/// <param name="interval">The interval of <paramref name="outputs"/>.</param>
	/// <param name="reduce">Computes the expected value from the inputs of one interval, in
	///   ascending time order.</param>
	/// <remarks>
	/// Only valid for inputs that start exactly on an interval boundary, so that no value is carried
	/// into an interval from before it. Provisional records are skipped, because their interval
	/// is not finished.
	/// </remarks>
	public static void AssertAggregatedFromInputs(
		TimeSeries inputs,
		TimeSeries outputs,
		TimeSpan interval,
		Func<IReadOnlyList<TimeValue>, double> reduce)
	{
		var finished = outputs.GetRange(DateTime.MinValue, DateTime.MaxValue)
			.Where(r => !r.IsProvisional)
			.ToList();
		Assert.IsNotEmpty(finished, "No finished record to check.");
		foreach (var record in finished)
		{
			var intervalEnd = record.Time + interval - TimeSpan.FromTicks(1);
			var intervalInputs = inputs.GetRange(record.Time, intervalEnd).ToList();
			Assert.AreEqual(reduce(intervalInputs), record.Value, 1e-9, $"Record at {record.Time:s}");
		}
	}
}
