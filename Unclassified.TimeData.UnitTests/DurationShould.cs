namespace Unclassified.TimeData.UnitTests;

[TestClass]
public class DurationShould
{
	#region Constructors

	[TestMethod]
	public void InitializeZero()
	{
		var duration = new Duration();

		Assert.AreEqual(0, duration.Months);
		Assert.AreEqual(0, duration.Ticks);
	}

	[TestMethod]
	public void InitializeTimeSpan()
	{
		var timeSpan = new TimeSpan(1, 2, 3);

		var duration = new Duration(timeSpan);

		Assert.AreEqual(0, duration.Months);
		Assert.AreEqual(timeSpan.Ticks, duration.Ticks);
	}

	[TestMethod]
	public void InitializeTicks()
	{
		const long ticks = 1234567890;

		var duration = new Duration(ticks);

		Assert.AreEqual(0, duration.Months);
		Assert.AreEqual(ticks, duration.Ticks);
	}

	[TestMethod]
	public void InitializeTicksAndMonths()
	{
		const long ticks = 1234567890;
		const int months = 456;

		var duration = new Duration(ticks, months);

		Assert.AreEqual(months, duration.Months);
		Assert.AreEqual(ticks, duration.Ticks);
	}

	[TestMethod]
	public void InitializeFromSeconds()
	{
		var duration = Duration.FromSeconds(3);

		Assert.AreEqual(0, duration.Months);
		Assert.AreEqual(TimeSpan.FromSeconds(3).Ticks, duration.Ticks);
	}

	[TestMethod]
	public void InitializeFromMinutes()
	{
		var duration = Duration.FromMinutes(4);

		Assert.AreEqual(0, duration.Months);
		Assert.AreEqual(TimeSpan.FromMinutes(4).Ticks, duration.Ticks);
	}

	[TestMethod]
	public void InitializeFromHours()
	{
		var duration = Duration.FromHours(5);

		Assert.AreEqual(0, duration.Months);
		Assert.AreEqual(TimeSpan.FromHours(5).Ticks, duration.Ticks);
	}

	[TestMethod]
	public void InitializeFromDays()
	{
		var duration = Duration.FromDays(6);

		Assert.AreEqual(0, duration.Months);
		Assert.AreEqual(TimeSpan.FromDays(6).Ticks, duration.Ticks);
	}

	[TestMethod]
	public void InitializeFromMonths()
	{
		var duration = Duration.FromMonths(7);

		Assert.AreEqual(7, duration.Months);
		Assert.AreEqual(0, duration.Ticks);
	}

	[TestMethod]
	public void InitializeFromYears()
	{
		var duration = Duration.FromYears(8);

		Assert.AreEqual(8 * 12, duration.Months);
		Assert.AreEqual(0, duration.Ticks);
	}

	#endregion Constructors

	#region Parsing

	[TestMethod]
	public void ParseWithAllComponents()
	{
		var duration = Duration.Parse("P1Y2M3DT4H5M6.7S");

		Assert.AreEqual(1 * 12 + 2, duration.Months);
		Assert.AreEqual(((((3 * 24 + 4) * 60 + 5) * 60 + 6) * 1000 + 700) * TimeSpan.TicksPerMillisecond, duration.Ticks);
	}

	[TestMethod]
	public void ParseWithAllComponentsLowerCase()
	{
		var duration = Duration.Parse("p1y2m3dt4h5m6.7s");

		Assert.AreEqual(1 * 12 + 2, duration.Months);
		Assert.AreEqual(((((3 * 24 + 4) * 60 + 5) * 60 + 6) * 1000 + 700) * TimeSpan.TicksPerMillisecond, duration.Ticks);
	}

	[TestMethod]
	public void ParseWithDateOnly()
	{
		var duration = Duration.Parse("P1Y2M3D");

		Assert.AreEqual(1 * 12 + 2, duration.Months);
		Assert.AreEqual(3 * TimeSpan.TicksPerDay, duration.Ticks);
	}

	[TestMethod]
	public void ParseWithDateOnlyAndSeparator()
	{
		var duration = Duration.Parse("P1Y2M3DT");

		Assert.AreEqual(1 * 12 + 2, duration.Months);
		Assert.AreEqual(3 * TimeSpan.TicksPerDay, duration.Ticks);
	}

	[TestMethod]
	public void ParseWithTimeOnly()
	{
		var duration = Duration.Parse("PT4H5M6.7S");

		Assert.AreEqual(0, duration.Months);
		Assert.AreEqual((((4 * 60 + 5) * 60 + 6) * 1000 + 700) * TimeSpan.TicksPerMillisecond, duration.Ticks);
	}

	[TestMethod]
	public void ParseWithTimeOnlyDecimalComma()
	{
		var duration = Duration.Parse("PT4H5M6,7S");

		Assert.AreEqual(0, duration.Months);
		Assert.AreEqual((((4 * 60 + 5) * 60 + 6) * 1000 + 700) * TimeSpan.TicksPerMillisecond, duration.Ticks);
	}

	[TestMethod]
	public void ParseWithIntegerSeconds()
	{
		var duration = Duration.Parse("PT4H5M6S");

		Assert.AreEqual(0, duration.Months);
		Assert.AreEqual(((4 * 60 + 5) * 60 + 6) * TimeSpan.TicksPerSecond, duration.Ticks);
	}

	[TestMethod]
	public void ParseWithTimeOverflow()
	{
		var duration = Duration.Parse("PT25H62M63S");

		Assert.AreEqual(0, duration.Months);
		Assert.AreEqual(((25 * 60 + 62) * 60 + 63) * TimeSpan.TicksPerSecond, duration.Ticks);
	}

	[TestMethod]
	public void NotParseInvalidDate()
	{
		Assert.ThrowsException<FormatException>(() => Duration.Parse("P_Y2M3DT4H5M6.7S"));
		Assert.ThrowsException<FormatException>(() => Duration.Parse("PY2M3DT4H5M6.7S"));
		Assert.ThrowsException<FormatException>(() => Duration.Parse("P1YM3DT4H5M6.7S"));
	}

	[TestMethod]
	public void NotParseInvalidTime()
	{
		Assert.ThrowsException<FormatException>(() => Duration.Parse("P1Y2M3D4H5M6.7S"));
		Assert.ThrowsException<FormatException>(() => Duration.Parse("P1Y2M3DTH5M6.7S"));
		Assert.ThrowsException<FormatException>(() => Duration.Parse("P1Y2M3DT4H5M6-7S"));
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
	public void NotParseComponentTooLarge(string value)
	{
		Assert.ThrowsException<FormatException>(() => Duration.Parse(value));
		Assert.IsFalse(Duration.TryParse(value, out _));
	}

	[TestMethod]
	public void ParseLargestDayCountWithinTicks()
	{
		var duration = Duration.Parse("P10000000D");

		Assert.AreEqual(10_000_000 * TimeSpan.TicksPerDay, duration.Ticks);
	}

	#endregion Parsing

	#region Information properties

	[TestMethod]
	[DataRow("PT0S", DurationUnit.None)]
	[DataRow("P0D", DurationUnit.None)]
	[DataRow("PT0.0000001S", DurationUnit.Nanoseconds)]
	[DataRow("PT0.0000002S", DurationUnit.Nanoseconds)]
	[DataRow("PT0.000001S", DurationUnit.Microseconds)]
	[DataRow("PT0.000003S", DurationUnit.Microseconds)]
	[DataRow("PT0.001S", DurationUnit.Milliseconds)]
	[DataRow("PT0.003S", DurationUnit.Milliseconds)]
	[DataRow("PT0.01S", DurationUnit.Milliseconds)]
	[DataRow("PT1S", DurationUnit.Seconds)]
	[DataRow("PT3S", DurationUnit.Seconds)]
	[DataRow("PT3M2S", DurationUnit.Seconds)]
	[DataRow("PT1M", DurationUnit.Minutes)]
	[DataRow("PT3H5M", DurationUnit.Minutes)]
	[DataRow("P1DT5H6M", DurationUnit.Minutes)]
	[DataRow("PT1H", DurationUnit.Hours)]
	[DataRow("PT3H", DurationUnit.Hours)]
	[DataRow("P1DT5H", DurationUnit.Hours)]
	[DataRow("P1D", DurationUnit.Days)]
	[DataRow("P3D", DurationUnit.Days)]
	[DataRow("P2M3D", DurationUnit.Days)]
	[DataRow("P1M", DurationUnit.Months)]
	[DataRow("P2M", DurationUnit.Months)]
	[DataRow("P2Y2M", DurationUnit.Months)]
	[DataRow("P1Y", DurationUnit.Years)]
	[DataRow("P4Y", DurationUnit.Years)]
	[DataRow("P10Y", DurationUnit.Decades)]
	[DataRow("P30Y", DurationUnit.Decades)]
	[DataRow("P100Y", DurationUnit.Centuries)]
	[DataRow("P400Y", DurationUnit.Centuries)]
	[DataRow("P1000Y", DurationUnit.Centuries)]
	public void GetSmallestUnit(string durationStr, DurationUnit smallestUnit)
	{
		var duration = Duration.Parse(durationStr);

		Assert.AreEqual(smallestUnit, duration.SmallestUnit);
	}

	[TestMethod]
	public void GetApproxTicksWithTicksOnly()
	{
		const long ticks = 1234567890;
		var duration = new Duration(ticks, 0);

		Assert.AreEqual(ticks, duration.ApproxTicks);
	}

	[TestMethod]
	public void GetApproxTicksWithMonthsOnly()
	{
		const int months = 3;
		var duration = new Duration(0, months);

		Assert.AreEqual(months * 30 * TimeSpan.TicksPerDay, duration.ApproxTicks);
	}

	[TestMethod]
	public void GetApproxTicksWithTicksAndMonths()
	{
		const long ticks = 1234567890;
		const int months = 5;
		var duration = new Duration(ticks, months);

		Assert.AreEqual(ticks + months * 30 * TimeSpan.TicksPerDay, duration.ApproxTicks);
	}

	[TestMethod]
	public void GetApproxTicksNegative()
	{
		const long ticks = -1234567890;
		const int months = -5;
		var duration = new Duration(ticks, months);

		Assert.AreEqual(ticks + months * 30 * TimeSpan.TicksPerDay, duration.ApproxTicks);
	}

	[TestMethod]
	public void GetApproxTicksZero()
	{
		var duration = Duration.Zero;

		Assert.AreEqual(0, duration.ApproxTicks);
	}

	[TestMethod]
	public void GetApproxTimeSpan()
	{
		const long ticks = 1234567890;
		const int months = 5;
		var duration = new Duration(ticks, months);

		Assert.AreEqual(new TimeSpan(ticks + months * 30 * TimeSpan.TicksPerDay), duration.ApproxTimeSpan);
	}

	[TestMethod]
	public void GetApproxTimeSpanZero()
	{
		var duration = Duration.Zero;

		Assert.AreEqual(TimeSpan.Zero, duration.ApproxTimeSpan);
	}

	#endregion Information properties

	#region String formatting

	[TestMethod]
	public void ConvertToStringWithAllComponents()
	{
		const int years = 4;
		const int months = 5;
		const int days = 6;
		const int hours = 1;
		const int minutes = 2;
		const int seconds = 3;
		const int milliseconds = 456;

		var timeSpan = new TimeSpan(days, hours, minutes, seconds, milliseconds);
		const int totalMonths = years * 12 + months;

		var duration = new Duration(timeSpan.Ticks, totalMonths);

		Assert.AreEqual($"P{years}Y{months}M{days}DT{hours}H{minutes}M{seconds}.{milliseconds}S", duration.ToString());
	}

	[TestMethod]
	public void ConvertToStringWithDateOnly()
	{
		const int years = 4;
		const int months = 5;
		const int days = 6;
		const int hours = 0;
		const int minutes = 0;
		const int seconds = 0;

		var timeSpan = new TimeSpan(days, hours, minutes, seconds);
		const int totalMonths = years * 12 + months;

		var duration = new Duration(timeSpan.Ticks, totalMonths);

		Assert.AreEqual($"P{years}Y{months}M{days}D", duration.ToString());
	}

	[TestMethod]
	public void ConvertToStringWithTimeOnly()
	{
		const int years = 0;
		const int months = 0;
		const int days = 0;
		const int hours = 1;
		const int minutes = 2;
		const int seconds = 3;

		var timeSpan = new TimeSpan(days, hours, minutes, seconds);
		const int totalMonths = years * 12 + months;

		var duration = new Duration(timeSpan.Ticks, totalMonths);

		Assert.AreEqual($"PT{hours}H{minutes}M{seconds}S", duration.ToString());
	}

	[TestMethod]
	public void ConvertToStringWithMillisecondsOnly()
	{
		const int years = 0;
		const int months = 0;
		const int days = 0;
		const int hours = 0;
		const int minutes = 0;
		const int seconds = 0;
		const int milliseconds = 20;

		var timeSpan = new TimeSpan(days, hours, minutes, seconds, milliseconds);
		const int totalMonths = years * 12 + months;

		var duration = new Duration(timeSpan.Ticks, totalMonths);

		Assert.AreEqual($"PT{seconds}.02S", duration.ToString());
	}

	[TestMethod]
	public void ConvertToStringWithAllComponentsNegative()
	{
		const int years = 4;
		const int months = 5;
		const int days = 6;
		const int hours = 1;
		const int minutes = 2;
		const int seconds = 3;

		var timeSpan = new TimeSpan(days, hours, minutes, seconds);
		const int totalMonths = years * 12 + months;

		var duration = new Duration(-timeSpan.Ticks, -totalMonths);

		Assert.AreEqual($"-P{years}Y{months}M{days}DT{hours}H{minutes}M{seconds}S", duration.ToString());
	}

	[TestMethod]
	public void ConvertToStringWithMonthsNegative()
	{
		const int years = 4;
		const int months = 5;
		const int days = 6;
		const int hours = 1;
		const int minutes = 2;
		const int seconds = 3;

		var timeSpan = new TimeSpan(days, hours, minutes, seconds);
		const int totalMonths = years * 12 + months;

		var duration = new Duration(timeSpan.Ticks, -totalMonths);

		Assert.AreEqual($"P-{years}Y-{months}M{days}DT{hours}H{minutes}M{seconds}S", duration.ToString());
	}

	[TestMethod]
	public void ConvertToStringWithTicksNegative()
	{
		const int years = 4;
		const int months = 5;
		const int days = 6;
		const int hours = 1;
		const int minutes = 2;
		const int seconds = 3;

		var timeSpan = new TimeSpan(days, hours, minutes, seconds);
		const int totalMonths = years * 12 + months;

		var duration = new Duration(-timeSpan.Ticks, totalMonths);

		Assert.AreEqual($"P{years}Y{months}M-{days}DT-{hours}H-{minutes}M-{seconds}S", duration.ToString());
	}

	[TestMethod]
	public void ConvertToStringEmpty()
	{
		var duration = Duration.Zero;

		Assert.AreEqual("P0D", duration.ToString());
	}

	#endregion String formatting

	#region Alignment

	[TestMethod]
	public void RoundDownWithTicks()
	{
		var duration = new Duration(TimeSpan.FromMinutes(10));
		var time = new DateTime(2020, 1, 1, 9, 3, 25);

		var roundedTime = duration.Round(time);

		Assert.AreEqual(new DateTime(2020, 1, 1, 9, 0, 0), roundedTime);
	}

	[TestMethod]
	public void RoundDownAlignedWithTicks()
	{
		var duration = new Duration(TimeSpan.FromMinutes(10));
		var time = new DateTime(2020, 1, 1, 9, 10, 0);

		var roundedTime = duration.Round(time);

		Assert.AreEqual(new DateTime(2020, 1, 1, 9, 10, 0), roundedTime);
	}

	[TestMethod]
	public void RoundUpWithTicks()
	{
		var duration = new Duration(TimeSpan.FromMinutes(10));
		var time = new DateTime(2020, 1, 1, 9, 5, 2);

		var roundedTime = duration.Round(time);

		Assert.AreEqual(new DateTime(2020, 1, 1, 9, 10, 0), roundedTime);
	}

	[TestMethod]
	public void FloorWithTicks()
	{
		var duration = new Duration(TimeSpan.FromMinutes(10));
		var time = new DateTime(2020, 1, 1, 9, 7, 25);

		var roundedTime = duration.Floor(time);

		Assert.AreEqual(new DateTime(2020, 1, 1, 9, 0, 0), roundedTime);
	}

	[TestMethod]
	public void FloorAlignedWithTicks()
	{
		var duration = new Duration(TimeSpan.FromMinutes(10));
		var time = new DateTime(2020, 1, 1, 9, 0, 0);

		var roundedTime = duration.Floor(time);

		Assert.AreEqual(new DateTime(2020, 1, 1, 9, 0, 0), roundedTime);
	}

	[TestMethod]
	public void FloorWithTicksWeek()
	{
		var duration = new Duration(TimeSpan.FromDays(7));
		var time = new DateTime(2020, 1, 8, 9, 7, 25);

		var roundedTime = duration.Floor(time);

		// Aligns 7-day intervals (weeks) on Mondays
		Assert.AreEqual(new DateTime(2020, 1, 6, 0, 0, 0), roundedTime);
	}

	[TestMethod]
	public void CeilingWithTicks()
	{
		var duration = new Duration(TimeSpan.FromMinutes(10));
		var time = new DateTime(2020, 1, 1, 9, 3, 25);

		var roundedTime = duration.Ceiling(time);

		Assert.AreEqual(new DateTime(2020, 1, 1, 9, 10, 0), roundedTime);
	}

	[TestMethod]
	public void CeilingAlignedWithTicks()
	{
		var duration = new Duration(TimeSpan.FromMinutes(10));
		var time = new DateTime(2020, 1, 1, 9, 10, 0);

		var roundedTime = duration.Ceiling(time);

		Assert.AreEqual(new DateTime(2020, 1, 1, 9, 10, 0), roundedTime);
	}

	[TestMethod]
	public void RoundDownWithMonths()
	{
		var duration = new Duration(0, 3);
		var time = new DateTime(2020, 1, 1, 9, 3, 25);

		var roundedTime = duration.Round(time);

		Assert.AreEqual(new DateTime(2020, 1, 1), roundedTime);
	}

	[TestMethod]
	public void RoundDownAlignedWithMonths()
	{
		var duration = new Duration(0, 3);
		var time = new DateTime(2020, 1, 1);

		var roundedTime = duration.Round(time);

		Assert.AreEqual(new DateTime(2020, 1, 1), roundedTime);
	}

	[TestMethod]
	public void RoundUpWithMonths()
	{
		var duration = new Duration(0, 3);
		var time = new DateTime(2020, 2, 20);

		var roundedTime = duration.Round(time);

		Assert.AreEqual(new DateTime(2020, 4, 1), roundedTime);
	}

	[TestMethod]
	public void RoundUpAlignedWithMonths()
	{
		var duration = new Duration(0, 3);
		var time = new DateTime(2020, 4, 1);

		var roundedTime = duration.Round(time);

		Assert.AreEqual(new DateTime(2020, 4, 1), roundedTime);
	}

	[TestMethod]
	public void FloorWithMonths()
	{
		var duration = new Duration(0, 3);
		var time = new DateTime(2020, 3, 1, 9, 7, 25);

		var roundedTime = duration.Floor(time);

		Assert.AreEqual(new DateTime(2020, 1, 1), roundedTime);
	}

	[TestMethod]
	public void FloorAlignedWithMonths()
	{
		var duration = new Duration(0, 3);
		var time = new DateTime(2020, 1, 1);

		var roundedTime = duration.Floor(time);

		Assert.AreEqual(new DateTime(2020, 1, 1), roundedTime);
	}

	[TestMethod]
	public void CeilingWithMonths()
	{
		var duration = new Duration(0, 3);
		var time = new DateTime(2020, 1, 1, 9, 3, 25);

		var roundedTime = duration.Ceiling(time);

		Assert.AreEqual(new DateTime(2020, 4, 1), roundedTime);
	}

	[TestMethod]
	public void CeilingAlignedWithMonths()
	{
		var duration = new Duration(0, 3);
		var time = new DateTime(2020, 4, 1);

		var roundedTime = duration.Ceiling(time);

		Assert.AreEqual(new DateTime(2020, 4, 1), roundedTime);
	}

	[TestMethod]
	public void NotRoundWithTicksAndMonths()
	{
		var duration = new Duration(1, 1);
		var time = new DateTime(2020, 1, 1, 9, 3, 25);

		Assert.ThrowsException<InvalidOperationException>(() => duration.Round(time));
		Assert.ThrowsException<InvalidOperationException>(() => duration.Floor(time));
		Assert.ThrowsException<InvalidOperationException>(() => duration.Ceiling(time));
	}

	[TestMethod]
	public void NotRoundWithEmptyDuration()
	{
		var duration = new Duration(0, 0);
		var time = new DateTime(2020, 1, 1, 9, 3, 25);

		Assert.ThrowsException<InvalidOperationException>(() => duration.Round(time));
		Assert.ThrowsException<InvalidOperationException>(() => duration.Floor(time));
		Assert.ThrowsException<InvalidOperationException>(() => duration.Ceiling(time));
	}

	[TestMethod]
	public void IsAlignedWithTicks()
	{
		var duration = new Duration(TimeSpan.FromMinutes(10));
		var time1 = new DateTime(2020, 1, 1, 9, 3, 25);
		var time2 = new DateTime(2020, 1, 1, 9, 10, 0);

		Assert.AreEqual(false, duration.IsAligned(time1));
		Assert.AreEqual(true, duration.IsAligned(time2));
	}

	[TestMethod]
	public void IsAlignedWithMonths()
	{
		var duration = new Duration(0, 3);
		var time1 = new DateTime(2020, 1, 1, 9, 3, 25);
		var time2 = new DateTime(2020, 4, 1);

		Assert.AreEqual(false, duration.IsAligned(time1));
		Assert.AreEqual(true, duration.IsAligned(time2));
	}

	[TestMethod]
	public void CountStepsPositiveAligned()
	{
		// Ticks
		var duration = new Duration(TimeSpan.FromMinutes(10));
		var time1 = new DateTime(2020, 1, 1, 7, 30, 0);
		var time2 = new DateTime(2020, 1, 1, 9, 10, 0);

		long steps = duration.CountSteps(time1, time2);

		Assert.AreEqual(10, steps);

		// Months
		duration = new Duration(0, 3);
		time1 = new DateTime(2020, 1, 1);
		time2 = new DateTime(2020, 7, 1);

		steps = duration.CountSteps(time1, time2);

		Assert.AreEqual(2, steps);

		// Ticks and months
		duration = new Duration(TimeSpan.FromMinutes(10).Ticks, 2);
		time1 = new DateTime(2020, 1, 1, 7, 30, 0);
		time2 = new DateTime(2020, 5, 1, 7, 50, 0);

		steps = duration.CountSteps(time1, time2);

		Assert.AreEqual(2, steps);

	}

	[TestMethod]
	public void CountStepsNegativeAligned()
	{
		// Ticks
		var duration = new Duration(TimeSpan.FromMinutes(15));
		var time1 = new DateTime(2020, 1, 1, 10, 45, 0);
		var time2 = new DateTime(2020, 1, 1, 9, 15, 0);

		long steps = duration.CountSteps(time1, time2);

		Assert.AreEqual(-6, steps);

		// Months
		duration = new Duration(0, 2);
		time1 = new DateTime(2020, 8, 5);
		time2 = new DateTime(2020, 2, 5);

		steps = duration.CountSteps(time1, time2);

		Assert.AreEqual(-3, steps);
	}

	[TestMethod]
	public void CountStepsEqualAligned()
	{
		var duration = new Duration(TimeSpan.FromMinutes(15));
		var time = new DateTime(2020, 1, 1, 9, 15, 0);

		long steps = duration.CountSteps(time, time);

		Assert.AreEqual(0, steps);
	}

	[TestMethod]
	public void NotCountStepsUnaligned()
	{
		var duration = new Duration(TimeSpan.FromHours(3));
		var time1 = new DateTime(2020, 1, 1, 9, 0, 0);
		var time2 = new DateTime(2020, 1, 1, 12, 0, 1);

		Assert.ThrowsException<ArgumentException>(() => duration.CountSteps(time1, time2));

		duration = new Duration(0, 2);
		time1 = new DateTime(2020, 1, 1);
		time2 = new DateTime(2020, 6, 1);

		Assert.ThrowsException<ArgumentException>(() => duration.CountSteps(time1, time2));
	}

	#endregion Alignment

	#region Equality members

	[TestMethod]
	public void BeEqual()
	{
		var duration1 = new Duration(123, 45);
		var duration2 = new Duration(123, 45);

		Assert.AreEqual(true, duration1.Equals(duration2));
		Assert.AreEqual(true, duration1.Equals((object)duration2));
		Assert.AreEqual(true, duration1 == duration2);
		Assert.AreEqual(false, duration1 != duration2);
	}

	[TestMethod]
	public void NotBeEqualDifferentTicks()
	{
		var duration1 = new Duration(123, 45);
		var duration2 = new Duration(124, 45);

		Assert.IsFalse(duration1.Equals(duration2));
		Assert.IsFalse(duration1.Equals((object)duration2));
		Assert.IsFalse(duration1 == duration2);
		Assert.IsTrue(duration1 != duration2);
	}

	[TestMethod]
	public void NotBeEqualDifferentMonths()
	{
		var duration1 = new Duration(123, 45);
		var duration2 = new Duration(123, 44);

		Assert.IsFalse(duration1.Equals(duration2));
		Assert.IsFalse(duration1.Equals((object)duration2));
		Assert.IsFalse(duration1 == duration2);
		Assert.IsTrue(duration1 != duration2);
	}

	[TestMethod]
	public void NotBeEqualAllDifferent()
	{
		var duration1 = new Duration(123, 45);
		var duration2 = new Duration(0, 0);

		Assert.IsFalse(duration1.Equals(duration2));
		Assert.IsFalse(duration1.Equals((object)duration2));
		Assert.IsFalse(duration1 == duration2);
		Assert.IsTrue(duration1 != duration2);
	}

	[TestMethod]
	public void NotBeEqualDifferentType()
	{
		var duration1 = new Duration(123, 45);
		object obj2 = new object();

		Assert.IsFalse(duration1.Equals(obj2));
		Assert.IsFalse(duration1.Equals(obj2));
	}

	#endregion Equality members

	#region Operators

	[TestMethod]
	public void Add()
	{
		const long ticks1 = 12345678;
		const long ticks2 = 45678901;
		const int months1 = 23;
		const int months2 = 78;

		var duration1 = new Duration(ticks1, months1);
		var duration2 = new Duration(ticks2, months2);

		var duration = duration1 + duration2;

		Assert.AreEqual(months1 + months2, duration.Months);
		Assert.AreEqual(ticks1 + ticks2, duration.Ticks);
	}

	[TestMethod]
	public void Subtract()
	{
		const long ticks1 = 45678901;
		const long ticks2 = 12345678;
		const int months1 = 78;
		const int months2 = 23;

		var duration1 = new Duration(ticks1, months1);
		var duration2 = new Duration(ticks2, months2);

		var duration = duration1 - duration2;

		Assert.AreEqual(months1 - months2, duration.Months);
		Assert.AreEqual(ticks1 - ticks2, duration.Ticks);
	}

	[TestMethod]
	public void SubtractToNegative()
	{
		const long ticks1 = 12345678;
		const long ticks2 = 45678901;
		const int months1 = 23;
		const int months2 = 78;

		var duration1 = new Duration(ticks1, months1);
		var duration2 = new Duration(ticks2, months2);

		var duration = duration1 - duration2;

		Assert.AreEqual(months1 - months2, duration.Months);
		Assert.AreEqual(ticks1 - ticks2, duration.Ticks);
	}

	[TestMethod]
	public void Multiply()
	{
		const long ticks = 12345678;
		const int months = 23;
		const double factor = 3;

		var duration = new Duration(ticks, months);

		var newDuration = duration * factor;

		Assert.AreEqual(months * factor, newDuration.Months);
		Assert.AreEqual(ticks * factor, newDuration.Ticks);
	}

	[TestMethod]
	public void MultiplyReversed()
	{
		const long ticks = 12345678;
		const int months = 23;
		const double factor = 3;

		var duration = new Duration(ticks, months);

		var newDuration = factor * duration;

		Assert.AreEqual(months * factor, newDuration.Months);
		Assert.AreEqual(ticks * factor, newDuration.Ticks);
	}

	[TestMethod]
	public void DivideTicks()
	{
		const long ticks1 = 100_000;
		const long ticks2 = 100;

		var duration1 = new Duration(ticks1, 0);
		var duration2 = new Duration(ticks2, 0);

		double fraction = duration1 / duration2;

		Assert.AreEqual(ticks1 / ticks2, fraction);
	}

	[TestMethod]
	public void NotDivideMixed()
	{
		Assert.ThrowsException<InvalidOperationException>(() => new Duration(1, 0) / new Duration(0, 1));
		Assert.ThrowsException<InvalidOperationException>(() => new Duration(0, 1) / new Duration(1, 0));
		Assert.ThrowsException<InvalidOperationException>(() => new Duration(1, 1) / new Duration(0, 0));
		Assert.ThrowsException<InvalidOperationException>(() => new Duration(0, 0) / new Duration(1, 1));
		Assert.ThrowsException<InvalidOperationException>(() => new Duration(1, 1) / new Duration(1, 1));
	}

	[TestMethod]
	public void DivideMonths()
	{
		const int months1 = 24;
		const int months2 = 3;

		var duration1 = new Duration(0, months1);
		var duration2 = new Duration(0, months2);

		double fraction = duration1 / duration2;

		Assert.AreEqual(months1 / months2, fraction);
	}

	[TestMethod]
	public void DivideByFactor()
	{
		const long ticks = 99999999;
		const int months = 24;
		const double divisor = 3;

		var duration = new Duration(ticks, months);

		var newDuration = duration / divisor;

		Assert.AreEqual((int)(months / divisor), newDuration.Months);
		Assert.AreEqual((long)(ticks / divisor), newDuration.Ticks);
	}

	[TestMethod]
	public void AddToDateTime()
	{
		var dateTime = new DateTime(2001, 2, 3, 6, 7, 8);
		const long ticks = 12345678;
		const int months = 23;
		var duration = new Duration(ticks, months);

		var newDateTime = dateTime + duration;

		Assert.AreEqual(dateTime.AddMonths(months).AddTicks(ticks), newDateTime);
	}

	[TestMethod]
	public void SubtractFromDateTime()
	{
		var dateTime = new DateTime(2001, 2, 3, 6, 7, 8);
		const long ticks = 12345678;
		const int months = 23;
		var duration = new Duration(ticks, months);

		var newDateTime = dateTime - duration;

		Assert.AreEqual(dateTime.AddMonths(-months).AddTicks(-ticks), newDateTime);
	}

	[TestMethod]
	public void AddToDateTimeOffset()
	{
		var dateTime = new DateTimeOffset(2001, 2, 3, 6, 7, 8, TimeSpan.FromHours(2));
		const long ticks = 12345678;
		const int months = 23;
		var duration = new Duration(ticks, months);

		var newDateTime = dateTime + duration;

		Assert.AreEqual(dateTime.AddMonths(months).AddTicks(ticks), newDateTime);
	}

	[TestMethod]
	public void SubtractFromDateTimeOffset()
	{
		var dateTime = new DateTimeOffset(2001, 2, 3, 6, 7, 8, TimeSpan.FromHours(2));
		const long ticks = 12345678;
		const int months = 23;
		var duration = new Duration(ticks, months);

		var newDateTime = dateTime - duration;

		Assert.AreEqual(dateTime.AddMonths(-months).AddTicks(-ticks), newDateTime);
	}

	[TestMethod]
	public void CastFromTimeSpan()
	{
		var timeSpan = new TimeSpan(1, 2, 3);

		var duration = (Duration)timeSpan;

		Assert.AreEqual(0, duration.Months);
		Assert.AreEqual(timeSpan.Ticks, duration.Ticks);
	}

	#endregion Operators

	#region Divisable

	[TestMethod]
	[DataRow("P0D", "PT1M")]
	[DataRow("P0D", "P1Y")]
	[DataRow("PT15M", "PT1M")]
	[DataRow("PT15M", "PT3M")]
	[DataRow("PT15M", "PT5M")]
	[DataRow("PT1H", "PT1M")]
	[DataRow("PT1H", "PT5M")]
	[DataRow("PT1H", "PT10M")]
	[DataRow("PT1H", "PT30M")]
	[DataRow("PT1H", "PT1H")]
	[DataRow("P1D", "PT1H")]
	[DataRow("P1D", "PT2H")]
	[DataRow("P1D", "PT3H")]
	[DataRow("P1D", "PT6H")]
	[DataRow("P1D", "PT12H")]
	[DataRow("P1D", "P1D")]
	[DataRow("P7D", "PT3H")]
	[DataRow("P7D", "P1D")]
	[DataRow("P7D", "P7D")]
	[DataRow("P1M", "PT1H")]
	[DataRow("P1M", "PT12H")]
	[DataRow("P1M", "P1D")]
	[DataRow("P1M", "P1M")]
	[DataRow("P3M", "P1M")]
	[DataRow("P3M", "P3M")]
	[DataRow("P1Y", "P3M")]
	[DataRow("P1Y", "P6M")]
	public void BeDivisable(string a, string b)
	{
		Assert.IsTrue(Duration.Parse(a).IsDivisableBy(Duration.Parse(b)));
	}

	[TestMethod]
	[DataRow("PT1M", "P0D")]
	[DataRow("P1Y", "P0D")]
	[DataRow("PT15M", "PT10M")]
	[DataRow("PT1H", "PT7M")]
	[DataRow("PT1H", "PT45M")]
	[DataRow("PT1H", "PT90M")]
	[DataRow("PT1H", "PT2H")]
	[DataRow("P1D", "PT5H")]
	[DataRow("P1D", "P2D")]
	[DataRow("P7D", "P2D")]
	[DataRow("P7D", "P5D")]
	[DataRow("P7D", "P10D")]
	[DataRow("P7D", "P1M")]
	[DataRow("P1M", "PT10H")]
	[DataRow("P1M", "P7D")]
	[DataRow("P1M", "P2M")]
	[DataRow("P1Y", "P5M")]
	public void NotBeDivisable(string a, string b)
	{
		Assert.IsFalse(Duration.Parse(a).IsDivisableBy(Duration.Parse(b)));
	}

	#endregion Divisable
}
