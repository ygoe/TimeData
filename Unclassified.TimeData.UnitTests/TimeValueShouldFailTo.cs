namespace Unclassified.TimeData.UnitTests;

/// <summary>
/// Shows how <see cref="TimeValue.Validate"/> rejects non-finite values and invalid flag combinations.
/// </summary>
[TestClass]
public class TimeValueShouldFailTo
{
	/// <summary>
	/// Checks that Validate throws an <see cref="InvalidOperationException"/> for a non-finite
	/// value.
	/// </summary>
	[TestMethod]
	[DataRow(double.NaN)]
	[DataRow(double.PositiveInfinity)]
	[DataRow(double.NegativeInfinity)]
	public void ValidateNonFiniteValue(double value)
	{
		var record = new TimeValue(value);

		Assert.ThrowsExactly<InvalidOperationException>(() => record.Validate());
	}

	/// <summary>
	/// Checks that Validate throws an <see cref="InvalidOperationException"/> for a non-finite
	/// minimum value.
	/// </summary>
	[TestMethod]
	[DataRow(double.NaN)]
	[DataRow(double.PositiveInfinity)]
	[DataRow(double.NegativeInfinity)]
	public void ValidateNonFiniteMinValue(double minValue)
	{
		var record = new TimeValue(0, minValue, 2);

		Assert.ThrowsExactly<InvalidOperationException>(() => record.Validate());
	}

	/// <summary>
	/// Checks that Validate throws an <see cref="InvalidOperationException"/> for a non-finite
	/// maximum value.
	/// </summary>
	[TestMethod]
	[DataRow(double.NaN)]
	[DataRow(double.PositiveInfinity)]
	[DataRow(double.NegativeInfinity)]
	public void ValidateNonFiniteMaxValue(double maxValue)
	{
		var record = new TimeValue(0, 1, maxValue);

		Assert.ThrowsExactly<InvalidOperationException>(() => record.Validate());
	}

	/// <summary>
	/// Checks that Validate throws an <see cref="InvalidOperationException"/> for a Missing record
	/// that is also Implausible or Incomplete.
	/// </summary>
	[TestMethod]
	[DataRow(TimeValueFlags.Implausible)]
	[DataRow(TimeValueFlags.Incomplete)]
	public void ValidateMissingWithQualityFlag(TimeValueFlags flag)
	{
		var record = new TimeValue(0, TimeValueFlags.Missing | flag);

		Assert.ThrowsExactly<InvalidOperationException>(() => record.Validate());
	}
}
