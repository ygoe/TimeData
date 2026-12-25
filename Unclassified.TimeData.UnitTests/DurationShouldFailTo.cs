namespace Unclassified.TimeData.UnitTests;

/// <summary>
/// Shows how <see cref="Duration"/> rejects invalid strings and operations that mix or lack units.
/// </summary>
[TestClass]
public class DurationShouldFailTo
{
	/// <summary>
	/// Checks that parsing an empty string or one without the leading "P" throws a
	/// <see cref="FormatException"/>.
	/// </summary>
	[TestMethod]
	[DataRow("")]
	[DataRow("15min")]
	public void ParseOtherFormat(string value)
	{
		Assert.ThrowsExactly<FormatException>(() => Duration.Parse(value));
	}

	/// <summary>
	/// Checks that parsing a malformed date part throws a <see cref="FormatException"/>.
	/// </summary>
	[TestMethod]
	[DataRow("P_Y2M3DT4H5M6.7S")]
	[DataRow("PY2M3DT4H5M6.7S")]
	[DataRow("P1YM3DT4H5M6.7S")]
	public void ParseInvalidDate(string value)
	{
		Assert.ThrowsExactly<FormatException>(() => Duration.Parse(value));
	}

	/// <summary>
	/// Checks that parsing a malformed or unseparated time part throws a
	/// <see cref="FormatException"/>.
	/// </summary>
	[TestMethod]
	[DataRow("P1Y2M3D4H5M6.7S")]
	[DataRow("P1Y2M3DTH5M6.7S")]
	[DataRow("P1Y2M3DT4H5M6-7S")]
	public void ParseInvalidTime(string value)
	{
		Assert.ThrowsExactly<FormatException>(() => Duration.Parse(value));
	}

	/// <summary>
	/// Checks that a component too large for the months or ticks makes Parse throw a
	/// <see cref="FormatException"/> and TryParse return false.
	/// </summary>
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

	/// <summary>
	/// Checks that rounding, flooring and the ceiling by a duration with both ticks and months
	/// throw an <see cref="InvalidOperationException"/>.
	/// </summary>
	[TestMethod]
	public void RoundWithTicksAndMonths()
	{
		var duration = new Duration(1, 1);
		var time = new DateTime(2020, 1, 1, 9, 3, 25);

		Assert.ThrowsExactly<InvalidOperationException>(() => duration.Round(time));
		Assert.ThrowsExactly<InvalidOperationException>(() => duration.Floor(time));
		Assert.ThrowsExactly<InvalidOperationException>(() => duration.Ceiling(time));
	}

	/// <summary>
	/// Checks that rounding, flooring and the ceiling by a zero duration throw an
	/// <see cref="InvalidOperationException"/>.
	/// </summary>
	[TestMethod]
	public void RoundWithEmptyDuration()
	{
		var duration = new Duration(0, 0);
		var time = new DateTime(2020, 1, 1, 9, 3, 25);

		Assert.ThrowsExactly<InvalidOperationException>(() => duration.Round(time));
		Assert.ThrowsExactly<InvalidOperationException>(() => duration.Floor(time));
		Assert.ThrowsExactly<InvalidOperationException>(() => duration.Ceiling(time));
	}

	/// <summary>
	/// Checks that counting the steps between times that are not a whole number of steps apart
	/// throws an <see cref="ArgumentException"/>.
	/// </summary>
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

	/// <summary>
	/// Checks that dividing durations that mix ticks and months throws an
	/// <see cref="InvalidOperationException"/>.
	/// </summary>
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
