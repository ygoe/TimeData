namespace Unclassified.TimeData.UnitTests;

/// <summary>
/// Shows how <see cref="Duration"/> rejects invalid strings and operations that mix or lack units.
/// </summary>
[TestClass]
public class DurationShouldFailTo
{
	[TestMethod]
	[DataRow("P_Y2M3DT4H5M6.7S")]
	[DataRow("PY2M3DT4H5M6.7S")]
	[DataRow("P1YM3DT4H5M6.7S")]
	public void ParseInvalidDate(string value)
	{
		Assert.ThrowsExactly<FormatException>(() => Duration.Parse(value));
	}

	[TestMethod]
	[DataRow("P1Y2M3D4H5M6.7S")]
	[DataRow("P1Y2M3DTH5M6.7S")]
	[DataRow("P1Y2M3DT4H5M6-7S")]
	public void ParseInvalidTime(string value)
	{
		Assert.ThrowsExactly<FormatException>(() => Duration.Parse(value));
	}

	[TestMethod]
	[DataRow("P200000000Y")]
	[DataRow("P3000000000M")]
	[DataRow("P11000000D")]
	[DataRow("P25000000D")]
	[DataRow("-P25000000D")]
	[DataRow("P3000000000D")]
	[DataRow("PT300000000H")]
	[DataRow("PT3000000000M")]
	[DataRow("PT1000000000000S")]
	[DataRow("P1000000DT1000000000H")]
	public void ParseComponentTooLarge(string value)
	{
		Assert.ThrowsExactly<FormatException>(() => Duration.Parse(value));
		Assert.IsFalse(Duration.TryParse(value, out _));
	}

	[TestMethod]
	public void RoundWithTicksAndMonths()
	{
		var duration = new Duration(1, 1);
		var time = new DateTime(2020, 1, 1, 9, 3, 25);

		Assert.ThrowsExactly<InvalidOperationException>(() => duration.Round(time));
		Assert.ThrowsExactly<InvalidOperationException>(() => duration.Floor(time));
		Assert.ThrowsExactly<InvalidOperationException>(() => duration.Ceiling(time));
	}

	[TestMethod]
	public void RoundWithEmptyDuration()
	{
		var duration = new Duration(0, 0);
		var time = new DateTime(2020, 1, 1, 9, 3, 25);

		Assert.ThrowsExactly<InvalidOperationException>(() => duration.Round(time));
		Assert.ThrowsExactly<InvalidOperationException>(() => duration.Floor(time));
		Assert.ThrowsExactly<InvalidOperationException>(() => duration.Ceiling(time));
	}

	[TestMethod]
	public void CountStepsUnaligned()
	{
		var duration = new Duration(TimeSpan.FromHours(3));
		var time1 = new DateTime(2020, 1, 1, 9, 0, 0);
		var time2 = new DateTime(2020, 1, 1, 12, 0, 1);

		Assert.ThrowsExactly<ArgumentException>(() => duration.CountSteps(time1, time2));

		duration = new Duration(0, 2);
		time1 = new DateTime(2020, 1, 1);
		time2 = new DateTime(2020, 6, 1);

		Assert.ThrowsExactly<ArgumentException>(() => duration.CountSteps(time1, time2));
	}

	[TestMethod]
	public void DivideMixed()
	{
		Assert.ThrowsExactly<InvalidOperationException>(() => new Duration(1, 0) / new Duration(0, 1));
		Assert.ThrowsExactly<InvalidOperationException>(() => new Duration(0, 1) / new Duration(1, 0));
		Assert.ThrowsExactly<InvalidOperationException>(() => new Duration(1, 1) / new Duration(0, 0));
		Assert.ThrowsExactly<InvalidOperationException>(() => new Duration(0, 0) / new Duration(1, 1));
		Assert.ThrowsExactly<InvalidOperationException>(() => new Duration(1, 1) / new Duration(1, 1));
	}
}
