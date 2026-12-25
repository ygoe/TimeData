using System.Globalization;

namespace Unclassified.TimeData.UnitTests;

/// <summary>
/// Tests the construction, parsing, formatting, alignment and arithmetic of <see cref="Duration"/>.
/// </summary>
[TestClass]
public class DurationShould
{
	#region Constructors

	/// <summary>
	/// Checks that the parameterless constructor creates a duration without months and ticks.
	/// </summary>
	[TestMethod]
	public void InitializeZero()
	{
		var duration = new Duration();

		Assert.AreEqual(0, duration.Months);
		Assert.AreEqual(0, duration.Ticks);
	}

	/// <summary>
	/// Checks that a duration created from a <see cref="TimeSpan"/> has its ticks and no months.
	/// </summary>
	[TestMethod]
	public void InitializeTimeSpan()
	{
		var timeSpan = new TimeSpan(1, 2, 3);

		var duration = new Duration(timeSpan);

		Assert.AreEqual(0, duration.Months);
		Assert.AreEqual(timeSpan.Ticks, duration.Ticks);
	}

	/// <summary>
	/// Checks that a duration created from ticks has those ticks and no months.
	/// </summary>
	[TestMethod]
	public void InitializeTicks()
	{
		const long ticks = 1234567890;

		var duration = new Duration(ticks);

		Assert.AreEqual(0, duration.Months);
		Assert.AreEqual(ticks, duration.Ticks);
	}

	/// <summary>
	/// Checks that a duration created from ticks and months keeps both.
	/// </summary>
	[TestMethod]
	public void InitializeTicksAndMonths()
	{
		const long ticks = 1234567890;
		const int months = 456;

		var duration = new Duration(ticks, months);

		Assert.AreEqual(months, duration.Months);
		Assert.AreEqual(ticks, duration.Ticks);
	}

	/// <summary>
	/// Checks that the factory methods for seconds, minutes, hours and days create the matching
	/// ticks and no months.
	/// </summary>
	[TestMethod]
	[DataRow("seconds", 3, 30_000_000L)]
	[DataRow("minutes", 4, 2_400_000_000L)]
	[DataRow("hours", 5, 180_000_000_000L)]
	[DataRow("days", 6, 5_184_000_000_000L)]
	public void InitializeFromTimeUnit(string unit, int count, long expectedTicks)
	{
		var duration = unit switch
		{
			"seconds" => Duration.FromSeconds(count),
			"minutes" => Duration.FromMinutes(count),
			"hours" => Duration.FromHours(count),
			"days" => Duration.FromDays(count),
			_ => throw new ArgumentOutOfRangeException(nameof(unit))
		};

		Assert.AreEqual(0, duration.Months);
		Assert.AreEqual(expectedTicks, duration.Ticks);
	}

	/// <summary>
	/// Checks that <see cref="Duration.FromMonths"/> creates the months and no ticks.
	/// </summary>
	[TestMethod]
	public void InitializeFromMonths()
	{
		var duration = Duration.FromMonths(7);

		Assert.AreEqual(7, duration.Months);
		Assert.AreEqual(0, duration.Ticks);
	}

	/// <summary>
	/// Checks that <see cref="Duration.FromYears"/> creates twelve months per year and no ticks.
	/// </summary>
	[TestMethod]
	public void InitializeFromYears()
	{
		var duration = Duration.FromYears(8);

		Assert.AreEqual(8 * 12, duration.Months);
		Assert.AreEqual(0, duration.Ticks);
	}

	#endregion Constructors

	#region Parsing

	/// <summary>
	/// Checks that parsing a duration with all date and time components gives its months and ticks.
	/// </summary>
	[TestMethod]
	public void ParseWithAllComponents()
	{
		var duration = Duration.Parse("P1Y2M3DT4H5M6.7S");

		Assert.AreEqual(1 * 12 + 2, duration.Months);
		Assert.AreEqual(((((3 * 24 + 4) * 60 + 5) * 60 + 6) * 1000 + 700) * TimeSpan.TicksPerMillisecond, duration.Ticks);
	}

	/// <summary>
	/// Checks that the designators of a duration are also parsed in lower case.
	/// </summary>
	[TestMethod]
	public void ParseWithAllComponentsLowerCase()
	{
		var duration = Duration.Parse("p1y2m3dt4h5m6.7s");

		Assert.AreEqual(1 * 12 + 2, duration.Months);
		Assert.AreEqual(((((3 * 24 + 4) * 60 + 5) * 60 + 6) * 1000 + 700) * TimeSpan.TicksPerMillisecond, duration.Ticks);
	}

	/// <summary>
	/// Checks that a duration with only date components is parsed.
	/// </summary>
	[TestMethod]
	public void ParseWithDateOnly()
	{
		var duration = Duration.Parse("P1Y2M3D");

		Assert.AreEqual(1 * 12 + 2, duration.Months);
		Assert.AreEqual(3 * TimeSpan.TicksPerDay, duration.Ticks);
	}

	/// <summary>
	/// Checks that a duration with only date components and a trailing time separator is parsed.
	/// </summary>
	[TestMethod]
	public void ParseWithDateOnlyAndSeparator()
	{
		var duration = Duration.Parse("P1Y2M3DT");

		Assert.AreEqual(1 * 12 + 2, duration.Months);
		Assert.AreEqual(3 * TimeSpan.TicksPerDay, duration.Ticks);
	}

	/// <summary>
	/// Checks that a duration with only time components and fractional seconds is parsed.
	/// </summary>
	[TestMethod]
	public void ParseWithTimeOnly()
	{
		var duration = Duration.Parse("PT4H5M6.7S");

		Assert.AreEqual(0, duration.Months);
		Assert.AreEqual((((4 * 60 + 5) * 60 + 6) * 1000 + 700) * TimeSpan.TicksPerMillisecond, duration.Ticks);
	}

	/// <summary>
	/// Checks that fractional seconds with a decimal comma are parsed.
	/// </summary>
	[TestMethod]
	public void ParseWithTimeOnlyDecimalComma()
	{
		var duration = Duration.Parse("PT4H5M6,7S");

		Assert.AreEqual(0, duration.Months);
		Assert.AreEqual((((4 * 60 + 5) * 60 + 6) * 1000 + 700) * TimeSpan.TicksPerMillisecond, duration.Ticks);
	}

	/// <summary>
	/// Checks that whole seconds without a fraction are parsed.
	/// </summary>
	[TestMethod]
	public void ParseWithIntegerSeconds()
	{
		var duration = Duration.Parse("PT4H5M6S");

		Assert.AreEqual(0, duration.Months);
		Assert.AreEqual(((4 * 60 + 5) * 60 + 6) * TimeSpan.TicksPerSecond, duration.Ticks);
	}

	/// <summary>
	/// Checks that time components beyond their usual range, like 25 hours or 62 minutes, are
	/// parsed as they are.
	/// </summary>
	[TestMethod]
	public void ParseWithTimeOverflow()
	{
		var duration = Duration.Parse("PT25H62M63S");

		Assert.AreEqual(0, duration.Months);
		Assert.AreEqual(((25 * 60 + 62) * 60 + 63) * TimeSpan.TicksPerSecond, duration.Ticks);
	}

	/// <summary>
	/// Checks that a day count of ten million, which still fits into the ticks, is parsed.
	/// </summary>
	[TestMethod]
	public void ParseLargestDayCountWithinTicks()
	{
		var duration = Duration.Parse("P10000000D");

		Assert.AreEqual(10_000_000 * TimeSpan.TicksPerDay, duration.Ticks);
	}

	/// <summary>
	/// Checks that a formatted duration, also a fractional or negative one, is parsed back unchanged.
	/// </summary>
	[TestMethod]
	[DataRow(0L, 0)]
	[DataRow(2 * TimeSpan.TicksPerDay + 3 * TimeSpan.TicksPerHour, 1)]
	[DataRow(TimeSpan.TicksPerSecond / 2, 0)]
	[DataRow(-TimeSpan.TicksPerHour, -2)]
	[DataRow(-TimeSpan.TicksPerDay, 1)]
	public void ParseFormattedDurationUnchanged(long ticks, int months)
	{
		var duration = new Duration(ticks, months);

		var parsedDuration = Duration.Parse(duration.ToString());

		Assert.AreEqual(duration, parsedDuration);
	}

	#endregion Parsing

	#region Information properties

	/// <summary>
	/// Checks that <see cref="Duration.SmallestUnit"/> is the smallest unit in which the duration
	/// is a whole number.
	/// </summary>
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

	/// <summary>
	/// Checks that the approximate ticks of a duration without months are its ticks.
	/// </summary>
	[TestMethod]
	public void GetApproxTicksWithTicksOnly()
	{
		const long ticks = 1234567890;
		var duration = new Duration(ticks, 0);

		Assert.AreEqual(ticks, duration.ApproxTicks);
	}

	/// <summary>
	/// Checks that the approximate ticks count a month as 30 days.
	/// </summary>
	[TestMethod]
	public void GetApproxTicksWithMonthsOnly()
	{
		const int months = 3;
		var duration = new Duration(0, months);

		Assert.AreEqual(months * 30 * TimeSpan.TicksPerDay, duration.ApproxTicks);
	}

	/// <summary>
	/// Checks that the approximate ticks add the ticks and 30 days per month.
	/// </summary>
	[TestMethod]
	public void GetApproxTicksWithTicksAndMonths()
	{
		const long ticks = 1234567890;
		const int months = 5;
		var duration = new Duration(ticks, months);

		Assert.AreEqual(ticks + months * 30 * TimeSpan.TicksPerDay, duration.ApproxTicks);
	}

	/// <summary>
	/// Checks that the approximate ticks of a negative duration are negative.
	/// </summary>
	[TestMethod]
	public void GetApproxTicksNegative()
	{
		const long ticks = -1234567890;
		const int months = -5;
		var duration = new Duration(ticks, months);

		Assert.AreEqual(ticks + months * 30 * TimeSpan.TicksPerDay, duration.ApproxTicks);
	}

	/// <summary>
	/// Checks that the approximate ticks of <see cref="Duration.Zero"/> are zero.
	/// </summary>
	[TestMethod]
	public void GetApproxTicksZero()
	{
		var duration = Duration.Zero;

		Assert.AreEqual(0, duration.ApproxTicks);
	}

	/// <summary>
	/// Checks that the approximate time span has the approximate ticks.
	/// </summary>
	[TestMethod]
	public void GetApproxTimeSpan()
	{
		const long ticks = 1234567890;
		const int months = 5;
		var duration = new Duration(ticks, months);

		Assert.AreEqual(new TimeSpan(ticks + months * 30 * TimeSpan.TicksPerDay), duration.ApproxTimeSpan);
	}

	/// <summary>
	/// Checks that the approximate time span of <see cref="Duration.Zero"/> is
	/// <see cref="TimeSpan.Zero"/>.
	/// </summary>
	[TestMethod]
	public void GetApproxTimeSpanZero()
	{
		var duration = Duration.Zero;

		Assert.AreEqual(TimeSpan.Zero, duration.ApproxTimeSpan);
	}

	#endregion Information properties

	#region String formatting

	/// <summary>
	/// Checks that a duration with all components is formatted with every designator and the
	/// milliseconds as a fraction.
	/// </summary>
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

	/// <summary>
	/// Checks that a duration without time components is formatted without the time part.
	/// </summary>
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

	/// <summary>
	/// Checks that a duration without date components is formatted with only the time part.
	/// </summary>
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

	/// <summary>
	/// Checks that a duration of only milliseconds is formatted as fractional seconds.
	/// </summary>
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

	/// <summary>
	/// Checks that a duration with negative months and ticks is formatted with a leading minus
	/// sign.
	/// </summary>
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

	/// <summary>
	/// Checks that negative months with positive ticks are formatted with a minus sign on each month
	/// component.
	/// </summary>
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

	/// <summary>
	/// Checks that negative ticks with positive months are formatted with a minus sign on each tick
	/// component.
	/// </summary>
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

	/// <summary>
	/// Checks that <see cref="Duration.Zero"/> is formatted as "P0D".
	/// </summary>
	[TestMethod]
	public void ConvertToStringEmpty()
	{
		var duration = Duration.Zero;

		Assert.AreEqual("P0D", duration.ToString());
	}

	#endregion String formatting

	#region Alignment

	/// <summary>
	/// Checks that rounding by a tick duration gives the nearest multiple.
	/// </summary>
	[TestMethod]
	[DataRow("2020-01-01T09:03:25", "2020-01-01T09:00:00")]
	[DataRow("2020-01-01T09:05:02", "2020-01-01T09:10:00")]
	[DataRow("2020-01-01T09:10:00", "2020-01-01T09:10:00")]
	public void RoundWithTicks(string time, string expected)
	{
		var duration = new Duration(TimeSpan.FromMinutes(10));

		var roundedTime = duration.Round(ParseTime(time));

		Assert.AreEqual(ParseTime(expected), roundedTime);
	}

	/// <summary>
	/// Checks that flooring by a tick duration gives the previous multiple, or the time itself when
	/// aligned.
	/// </summary>
	[TestMethod]
	[DataRow("2020-01-01T09:07:25", "2020-01-01T09:00:00")]
	[DataRow("2020-01-01T09:00:00", "2020-01-01T09:00:00")]
	public void FloorWithTicks(string time, string expected)
	{
		var duration = new Duration(TimeSpan.FromMinutes(10));

		var roundedTime = duration.Floor(ParseTime(time));

		Assert.AreEqual(ParseTime(expected), roundedTime);
	}

	/// <summary>
	/// Checks that flooring by seven days aligns to the start of a Monday.
	/// </summary>
	[TestMethod]
	public void FloorWithTicksWeek()
	{
		var duration = new Duration(TimeSpan.FromDays(7));
		var time = new DateTime(2020, 1, 8, 9, 7, 25);

		var roundedTime = duration.Floor(time);

		// Aligns 7-day intervals (weeks) on Mondays
		Assert.AreEqual(new DateTime(2020, 1, 6, 0, 0, 0), roundedTime);
	}

	/// <summary>
	/// Checks that the ceiling by a tick duration gives the next multiple, or the time itself when
	/// aligned.
	/// </summary>
	[TestMethod]
	[DataRow("2020-01-01T09:03:25", "2020-01-01T09:10:00")]
	[DataRow("2020-01-01T09:10:00", "2020-01-01T09:10:00")]
	public void CeilingWithTicks(string time, string expected)
	{
		var duration = new Duration(TimeSpan.FromMinutes(10));

		var roundedTime = duration.Ceiling(ParseTime(time));

		Assert.AreEqual(ParseTime(expected), roundedTime);
	}

	/// <summary>
	/// Checks that rounding by a month duration gives the nearest start of a multiple of months.
	/// </summary>
	[TestMethod]
	[DataRow("2020-01-01T09:03:25", "2020-01-01T00:00:00")]
	[DataRow("2020-01-01T00:00:00", "2020-01-01T00:00:00")]
	[DataRow("2020-02-20T00:00:00", "2020-04-01T00:00:00")]
	[DataRow("2020-04-01T00:00:00", "2020-04-01T00:00:00")]
	public void RoundWithMonths(string time, string expected)
	{
		var duration = new Duration(0, 3);

		var roundedTime = duration.Round(ParseTime(time));

		Assert.AreEqual(ParseTime(expected), roundedTime);
	}

	/// <summary>
	/// Checks that rounding by a month duration keeps the <see cref="DateTimeKind"/> of the time.
	/// </summary>
	[TestMethod]
	[DataRow("2020-01-10T00:00:00", DateTimeKind.Utc)]
	[DataRow("2020-02-20T00:00:00", DateTimeKind.Utc)]
	[DataRow("2020-01-10T00:00:00", DateTimeKind.Local)]
	[DataRow("2020-02-20T00:00:00", DateTimeKind.Local)]
	public void KeepKindWhenRoundingWithMonths(string time, DateTimeKind kind)
	{
		var duration = new Duration(0, 3);

		var roundedTime = duration.Round(DateTime.SpecifyKind(ParseTime(time), kind));

		Assert.AreEqual(kind, roundedTime.Kind);
	}

	/// <summary>
	/// Checks that flooring by a month duration gives the previous start of a multiple of months.
	/// </summary>
	[TestMethod]
	[DataRow("2020-03-01T09:07:25", "2020-01-01T00:00:00")]
	[DataRow("2020-01-01T00:00:00", "2020-01-01T00:00:00")]
	public void FloorWithMonths(string time, string expected)
	{
		var duration = new Duration(0, 3);

		var roundedTime = duration.Floor(ParseTime(time));

		Assert.AreEqual(ParseTime(expected), roundedTime);
	}

	/// <summary>
	/// Checks that the ceiling by a month duration gives the next start of a multiple of months.
	/// </summary>
	[TestMethod]
	[DataRow("2020-01-01T09:03:25", "2020-04-01T00:00:00")]
	[DataRow("2020-04-01T00:00:00", "2020-04-01T00:00:00")]
	public void CeilingWithMonths(string time, string expected)
	{
		var duration = new Duration(0, 3);

		var roundedTime = duration.Ceiling(ParseTime(time));

		Assert.AreEqual(ParseTime(expected), roundedTime);
	}

	/// <summary>
	/// Checks whether a time is a multiple of a tick duration.
	/// </summary>
	[TestMethod]
	public void IsAlignedWithTicks()
	{
		var duration = new Duration(TimeSpan.FromMinutes(10));
		var time1 = new DateTime(2020, 1, 1, 9, 3, 25);
		var time2 = new DateTime(2020, 1, 1, 9, 10, 0);

		Assert.IsFalse(duration.IsAligned(time1));
		Assert.IsTrue(duration.IsAligned(time2));
	}

	/// <summary>
	/// Checks whether a time is the start of a multiple of a month duration.
	/// </summary>
	[TestMethod]
	public void IsAlignedWithMonths()
	{
		var duration = new Duration(0, 3);
		var time1 = new DateTime(2020, 1, 1, 9, 3, 25);
		var time2 = new DateTime(2020, 4, 1);

		Assert.IsFalse(duration.IsAligned(time1));
		Assert.IsTrue(duration.IsAligned(time2));
	}

	/// <summary>
	/// Checks that the steps from an earlier to a later aligned time are counted for tick, month and
	/// mixed durations.
	/// </summary>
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

	/// <summary>
	/// Checks that the steps from a later to an earlier aligned time are counted as negative.
	/// </summary>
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

	/// <summary>
	/// Checks that there are no steps between equal times.
	/// </summary>
	[TestMethod]
	public void CountStepsEqualAligned()
	{
		var duration = new Duration(TimeSpan.FromMinutes(15));
		var time = new DateTime(2020, 1, 1, 9, 15, 0);

		long steps = duration.CountSteps(time, time);

		Assert.AreEqual(0, steps);
	}

	#endregion Alignment

	#region Equality members

	/// <summary>
	/// Checks that durations with the same ticks and months are equal through every equality
	/// member.
	/// </summary>
	[TestMethod]
	public void BeEqual()
	{
		var duration1 = new Duration(123, 45);
		var duration2 = new Duration(123, 45);

		Assert.IsTrue(duration1.Equals(duration2));
		Assert.IsTrue(duration1.Equals((object)duration2));
		Assert.IsTrue(duration1 == duration2);
		Assert.IsFalse(duration1 != duration2);
	}

	/// <summary>
	/// Checks that durations with different ticks or months are not equal.
	/// </summary>
	[TestMethod]
	[DataRow(124L, 45)]
	[DataRow(123L, 44)]
	[DataRow(0L, 0)]
	public void NotBeEqualDifferentComponents(long otherTicks, int otherMonths)
	{
		var duration1 = new Duration(123, 45);
		var duration2 = new Duration(otherTicks, otherMonths);

		Assert.IsFalse(duration1.Equals(duration2));
		Assert.IsFalse(duration1.Equals((object)duration2));
		Assert.IsFalse(duration1 == duration2);
		Assert.IsTrue(duration1 != duration2);
	}

	/// <summary>
	/// Checks that a duration is not equal to an object of another type.
	/// </summary>
	[TestMethod]
	public void NotBeEqualDifferentType()
	{
		var duration1 = new Duration(123, 45);
		object obj2 = new();

		Assert.IsFalse(duration1.Equals(obj2));
		Assert.IsFalse(duration1.Equals(obj2));
	}

	#endregion Equality members

	#region Operators

	/// <summary>
	/// Checks that adding durations adds their months and ticks separately.
	/// </summary>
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

	/// <summary>
	/// Checks that subtracting durations subtracts their months and ticks separately.
	/// </summary>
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

	/// <summary>
	/// Checks that subtracting a longer duration gives negative months and ticks.
	/// </summary>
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

	/// <summary>
	/// Checks that multiplying a duration by a factor multiplies its months and ticks.
	/// </summary>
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

	/// <summary>
	/// Checks that multiplying a factor by a duration multiplies its months and ticks.
	/// </summary>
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

	/// <summary>
	/// Checks that dividing two tick durations gives the ratio of their ticks.
	/// </summary>
	[TestMethod]
	[DataRow(100_000L, 100L, 1000.0)]
	[DataRow(10L, 4L, 2.5)]
	public void DivideTicks(long ticks1, long ticks2, double expected)
	{
		var duration1 = new Duration(ticks1, 0);
		var duration2 = new Duration(ticks2, 0);

		double fraction = duration1 / duration2;

		Assert.AreEqual(expected, fraction);
	}

	/// <summary>
	/// Checks that dividing two month durations gives the ratio of their months.
	/// </summary>
	[TestMethod]
	[DataRow(24, 3, 8.0)]
	[DataRow(3, 2, 1.5)]
	public void DivideMonths(int months1, int months2, double expected)
	{
		var duration1 = new Duration(0, months1);
		var duration2 = new Duration(0, months2);

		double fraction = duration1 / duration2;

		Assert.AreEqual(expected, fraction);
	}

	/// <summary>
	/// Checks that dividing a duration by a divisor divides its months and ticks, truncated.
	/// </summary>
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

	/// <summary>
	/// Checks that adding a duration to a <see cref="DateTime"/> adds its months and ticks.
	/// </summary>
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

	/// <summary>
	/// Checks that subtracting a duration from a <see cref="DateTime"/> subtracts its months and
	/// ticks.
	/// </summary>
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

	/// <summary>
	/// Checks that adding a duration to a <see cref="DateTimeOffset"/> adds its months and ticks.
	/// </summary>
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

	/// <summary>
	/// Checks that subtracting a duration from a <see cref="DateTimeOffset"/> subtracts its months
	/// and ticks.
	/// </summary>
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

	/// <summary>
	/// Checks that casting a <see cref="TimeSpan"/> to a duration keeps its ticks and adds no
	/// months.
	/// </summary>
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

	/// <summary>
	/// Checks that a duration is divisible by a duration that fits into it a whole number of times,
	/// also across days and months.
	/// </summary>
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

	/// <summary>
	/// Checks that a duration is not divisible by zero, a longer duration or one that does not fit
	/// into it a whole number of times.
	/// </summary>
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

	private static DateTime ParseTime(string time) => DateTime.Parse(time, CultureInfo.InvariantCulture);
}
