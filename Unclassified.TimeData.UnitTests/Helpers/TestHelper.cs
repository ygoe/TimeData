namespace Unclassified.TimeData.UnitTests.Helpers;

internal static class TestHelper
{
	/// <summary>
	/// UTC date used as the time anchor for tests. Resolves to today's UTC date. The aggregator
	/// uses <c>DateTime.UtcNow - destination.Config.Length</c> as the lower replay bound during
	/// <c>Initialize</c>, so a hard-coded past anchor would fall outside the window and tests would
	/// silently see no replay. Prefer this over <see cref="DateTime.UtcNow"/> directly so the call
	/// site can be tightened later (e.g. if the aggregator gains an injectable clock).
	/// </summary>
	public static DateTime TestAnchorDate { get; } = DateTime.UtcNow.Date;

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
}
