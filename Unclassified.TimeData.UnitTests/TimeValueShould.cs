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
	public void Validate()
	{
		// Main value
		var record = new TimeValue(3.14);
		record.Validate();

		record = new TimeValue(double.NaN);
		Assert.ThrowsException<InvalidOperationException>(() => record.Validate());

		record = new TimeValue(double.PositiveInfinity);
		Assert.ThrowsException<InvalidOperationException>(() => record.Validate());

		record = new TimeValue(double.NegativeInfinity);
		Assert.ThrowsException<InvalidOperationException>(() => record.Validate());

		// Min value
		record = new TimeValue(0, 1, 2);
		record.Validate();

		record = new TimeValue(0, double.NaN, 2);
		Assert.ThrowsException<InvalidOperationException>(() => record.Validate());

		record = new TimeValue(0, double.PositiveInfinity, 2);
		Assert.ThrowsException<InvalidOperationException>(() => record.Validate());

		record = new TimeValue(0, double.NegativeInfinity, 2);
		Assert.ThrowsException<InvalidOperationException>(() => record.Validate());

		// Max value
		record = new TimeValue(0, 1, double.NaN);
		Assert.ThrowsException<InvalidOperationException>(() => record.Validate());

		record = new TimeValue(0, 1, double.PositiveInfinity);
		Assert.ThrowsException<InvalidOperationException>(() => record.Validate());

		record = new TimeValue(0, 1, double.NegativeInfinity);
		Assert.ThrowsException<InvalidOperationException>(() => record.Validate());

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

		record = new TimeValue(0, TimeValueFlags.Missing | TimeValueFlags.Implausible);
		Assert.ThrowsException<InvalidOperationException>(() => record.Validate());

		record = new TimeValue(0, TimeValueFlags.Missing | TimeValueFlags.Incomplete);
		Assert.ThrowsException<InvalidOperationException>(() => record.Validate());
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
	}
}
