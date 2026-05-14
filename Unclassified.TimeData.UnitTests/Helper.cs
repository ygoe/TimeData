using System.Collections;

namespace Unclassified.TimeData.UnitTests;

internal class TempDirectory : IDisposable
{
	private readonly DirectoryInfo dirInfo;

	public TempDirectory()
	{
		dirInfo = Directory.CreateTempSubdirectory();
	}

	public string FullName => dirInfo.FullName;

	public void Dispose()
	{
		dirInfo.Delete(true);
	}
}

internal static class TestHelper
{
	public static DateTime GetUtcTime(DateTime date, int daysOffset, int hour, int minute, int second = 0)
	{
		return DateTime.SpecifyKind(date.Date + new TimeSpan(daysOffset, hour, minute, second), DateTimeKind.Utc);
	}

	// TODO: Include index in fail messages if >= 0
	public static void AssertRecord(TimeValue expectedRecord, TimeValue actualRecord, int index = -1)
	{
		if (expectedRecord.IsEmpty)
		{
			Assert.IsTrue(actualRecord.IsEmpty);
		}
		else
		{
			Assert.IsFalse(actualRecord.IsEmpty);
			Assert.AreEqual(expectedRecord.Time, actualRecord.Time);
			Assert.AreEqual(expectedRecord.Value, actualRecord.Value);
			Assert.AreEqual(expectedRecord.Flags & ~TimeValueFlags.Local, actualRecord.Flags);
		}
	}

	public static void AssertRecordWithMinMax(TimeValue expectedRecord, TimeValue actualRecord, int index = -1)
	{
		if (expectedRecord.IsEmpty)
		{
			Assert.IsTrue(actualRecord.IsEmpty);
		}
		else
		{
			Assert.IsFalse(actualRecord.IsEmpty);
			Assert.AreEqual(expectedRecord.Time, actualRecord.Time);
			Assert.AreEqual(expectedRecord.Value, actualRecord.Value);
			Assert.AreEqual(expectedRecord.MinValue, actualRecord.MinValue);
			Assert.AreEqual(expectedRecord.MaxValue, actualRecord.MaxValue);
			Assert.AreEqual(expectedRecord.Flags & ~TimeValueFlags.Local, actualRecord.Flags);
		}
	}

	public static void AssertRecordNoTime(TimeValue expectedRecord, TimeValue actualRecord, int index = -1)
	{
		if (expectedRecord.IsEmpty)
		{
			Assert.IsTrue(actualRecord.IsEmpty);
		}
		else
		{
			Assert.IsFalse(actualRecord.IsEmpty);
			Assert.AreEqual(expectedRecord.Value, actualRecord.Value);
			Assert.AreEqual(expectedRecord.Flags & ~TimeValueFlags.Local, actualRecord.Flags);
		}
	}

	public static void AssertRecordWithMinMaxNoTime(TimeValue expectedRecord, TimeValue actualRecord, int index = -1)
	{
		if (expectedRecord.IsEmpty)
		{
			Assert.IsTrue(actualRecord.IsEmpty);
		}
		else
		{
			Assert.IsFalse(actualRecord.IsEmpty);
			Assert.AreEqual(expectedRecord.Value, actualRecord.Value);
			Assert.AreEqual(expectedRecord.MinValue, actualRecord.MinValue);
			Assert.AreEqual(expectedRecord.MaxValue, actualRecord.MaxValue);
			Assert.AreEqual(expectedRecord.Flags & ~TimeValueFlags.Local, actualRecord.Flags);
		}
	}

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
