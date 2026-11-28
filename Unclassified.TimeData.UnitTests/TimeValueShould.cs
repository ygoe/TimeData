namespace Unclassified.TimeData.UnitTests;

[TestClass]
public class TimeValueShould
{
	[TestMethod]
	public void Construct()
	{
#pragma warning disable CS0618 // Constructor is marked obsolete to discourage its use, don't complain here
		var record = new TimeValue();
#pragma warning restore CS0618

		Assert.AreEqual(default, record.Time);
		Assert.AreEqual(0, record.Value);
		Assert.AreEqual(0, record.MinValue);
		Assert.AreEqual(0, record.MaxValue);
		Assert.AreEqual(TimeValueFlags.EmptyRecord, record.Flags);
	}

	[TestMethod]
	public void KeepEmptyInUniversalTime()
	{
		var record = TimeValue.Empty;

		Assert.AreEqual(DateTimeKind.Utc, record.Time.Kind);
		Assert.AreEqual(TimeValueFlags.EmptyRecord, record.Flags);
	}

	[TestMethod]
	[DataRow(DateTimeKind.Local)]
	[DataRow(DateTimeKind.Unspecified)]
	public void KeepLocalTimeOfEmptyRecord(DateTimeKind kind)
	{
		var time = new DateTime(2024, 1, 10, 7, 0, 0, kind);

		var record = TimeValue.EmptyFor(time);

		Assert.IsTrue(record.IsEmpty);
		Assert.AreEqual(time.Ticks, record.Time.Ticks);
		Assert.AreEqual(DateTimeKind.Local, record.Time.Kind);
	}

	[TestMethod]
	[DataRow(DateTimeKind.Utc, TimeValueFlags.Provisional)]
	[DataRow(DateTimeKind.Unspecified, TimeValueFlags.Unrated)]
	public void HashEqualEmptyRecordsEqually(DateTimeKind otherKind, TimeValueFlags otherExtraFlags)
	{
		var time = new DateTime(2024, 1, 10, 7, 0, 0, DateTimeKind.Utc);
		var record = TimeValue.EmptyFor(time);
		var otherTime = DateTime.SpecifyKind(time, otherKind);
		var otherRecord = new TimeValue(otherTime, 0, TimeValueFlags.EmptyRecord | otherExtraFlags);
		Assert.AreEqual(record, otherRecord);

		Assert.AreEqual(record.GetHashCode(), otherRecord.GetHashCode());
	}

	[TestMethod]
	public void GetFlagsProperties()
	{
		var record = new TimeValue(3.14);

		Assert.AreEqual(TimeValueFlags.Unrated, record.Flags);
		Assert.AreEqual(TimeValueFlags.Unrated, record.FlagsWithoutRating);
		Assert.IsTrue(record.IsUnrated);
		Assert.IsFalse(record.IsGood);
		Assert.IsFalse(record.IsWarning);
		Assert.IsFalse(record.IsError);
		Assert.IsFalse(record.IsMissing);
		Assert.IsFalse(record.IsEmpty);

		record = new TimeValue(3.14, TimeValueFlags.Good | TimeValueFlags.Incomplete);

		Assert.AreEqual(TimeValueFlags.Good | TimeValueFlags.Incomplete, record.Flags);
		Assert.AreEqual(TimeValueFlags.Incomplete, record.FlagsWithoutRating);
		Assert.IsFalse(record.IsUnrated);
		Assert.IsTrue(record.IsGood);
		Assert.IsFalse(record.IsWarning);
		Assert.IsFalse(record.IsError);
		Assert.IsFalse(record.IsMissing);
		Assert.IsFalse(record.IsEmpty);
		Assert.IsTrue(record.IsIncomplete);
		Assert.IsFalse(record.IsProvisional);

		record = new TimeValue(3.14, TimeValueFlags.Provisional);

		Assert.AreEqual(TimeValueFlags.Provisional, record.FlagsWithoutRating);
		Assert.IsTrue(record.IsProvisional);
		Assert.IsFalse(record.IsIncomplete);
	}

	[TestMethod]
	public void AcceptFiniteValuesAndAllowedFlags()
	{
		// Main value
		var record = new TimeValue(3.14);
		record.Validate();

		// Min and max value
		record = new TimeValue(0, 1, 2);
		record.Validate();

		// Flags
		record = new TimeValue(0, TimeValueFlags.Missing);
		record.Validate();

		record = new TimeValue(0, TimeValueFlags.Implausible);
		record.Validate();

		record = new TimeValue(0, TimeValueFlags.Incomplete);
		record.Validate();

		record = new TimeValue(0, TimeValueFlags.Provisional);
		record.Validate();

		record = new TimeValue(0, TimeValueFlags.Implausible | TimeValueFlags.Incomplete);
		record.Validate();

		record = new TimeValue(0, TimeValueFlags.Missing | TimeValueFlags.Provisional);
		record.Validate();
	}

	[TestMethod]
	public void BeEqual()
	{
		var record1 = new TimeValue(3.14, TimeValueFlags.Good | TimeValueFlags.Incomplete);
		var record2 = new TimeValue(3.14, TimeValueFlags.Good | TimeValueFlags.Incomplete);

		Assert.IsTrue(record1.Equals(record2));
		Assert.IsTrue(record1.Equals((object)record2));
		Assert.IsFalse(record1.Equals(new object()));
		Assert.IsTrue(record1 == record2);
		Assert.IsFalse(record1 != record2);
		Assert.AreEqual(record1.GetHashCode(), record2.GetHashCode());
	}

	[TestMethod]
	[DataRow(7, 3.14, 1.0, 5.0, TimeValueFlags.Good)]
	[DataRow(6, 3.15, 1.0, 5.0, TimeValueFlags.Good)]
	[DataRow(6, 3.14, 1.1, 5.0, TimeValueFlags.Good)]
	[DataRow(6, 3.14, 1.0, 5.1, TimeValueFlags.Good)]
	[DataRow(6, 3.14, 1.0, 5.0, TimeValueFlags.Warning)]
	public void NotBeEqualWithAnyDifferentPart(
		int otherHour,
		double otherValue,
		double otherMinValue,
		double otherMaxValue,
		TimeValueFlags otherFlags)
	{
		var time = new DateTime(2024, 1, 10, 6, 0, 0, DateTimeKind.Utc);
		var record = new TimeValue(time, 3.14, 1, 5, TimeValueFlags.Good);
		var otherTime = new DateTime(2024, 1, 10, otherHour, 0, 0, DateTimeKind.Utc);

		var otherRecord = new TimeValue(otherTime, otherValue, otherMinValue, otherMaxValue, otherFlags);

		Assert.AreNotEqual(record, otherRecord);
		Assert.IsTrue(record != otherRecord);
	}

	[TestMethod]
	public void BeEqualAsEmptyRecordsWithSameTime()
	{
		var time = new DateTime(2024, 1, 10, 7, 0, 0, DateTimeKind.Utc);
		var record = TimeValue.EmptyFor(time);

		// An empty record has no meaningful value
		var otherRecord = new TimeValue(time, 42, TimeValueFlags.EmptyRecord);

		Assert.AreEqual(record, otherRecord);
		Assert.AreNotEqual(record, TimeValue.EmptyFor(time.AddHours(1)));
	}

	[TestMethod]
	public void TruncateTimeToMilliseconds()
	{
		var time = new DateTime(2024, 1, 10, 7, 0, 0, 123, DateTimeKind.Utc);

		var record = new TimeValue(time.AddTicks(9_999), 1);

		Assert.AreEqual(time, record.Time);
	}

	[TestMethod]
	public void ConvertToUniversalTime()
	{
		var plusFive = TimeZoneInfo.CreateCustomTimeZone("Test+5", TimeSpan.FromHours(5), "Test+5", "Test+5");
		var localTime = new DateTime(2024, 1, 10, 7, 0, 0, DateTimeKind.Unspecified);
		var record = new TimeValue(localTime, 1, TimeValueFlags.Good);

		var converted = record.ToUniversalTime(plusFive);

		Assert.AreEqual(new DateTime(2024, 1, 10, 2, 0, 0, DateTimeKind.Utc), converted.Time);
		Assert.AreEqual(DateTimeKind.Utc, converted.Time.Kind);
		Assert.AreEqual(TimeValueFlags.Good, converted.Flags);
	}

	[TestMethod]
	public void ConvertToLocalTime()
	{
		var plusFive = TimeZoneInfo.CreateCustomTimeZone("Test+5", TimeSpan.FromHours(5), "Test+5", "Test+5");
		var utcTime = new DateTime(2024, 1, 10, 2, 0, 0, DateTimeKind.Utc);
		var record = new TimeValue(utcTime, 1, TimeValueFlags.Good);

		var converted = record.ToLocalTime(plusFive);

		Assert.AreEqual(new DateTime(2024, 1, 10, 7, 0, 0).Ticks, converted.Time.Ticks);
		Assert.AreEqual(DateTimeKind.Local, converted.Time.Kind);
		Assert.AreEqual(TimeValueFlags.Good | TimeValueFlags.Local, converted.Flags);
	}
}
