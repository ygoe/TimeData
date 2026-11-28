using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Unclassified.TimeData;

/// <summary>
/// Defines a time duration as per ISO 8601. In contrast to a <see cref="TimeSpan"/>, this type
/// handles months separately to smaller time units, as they vary in length. This duration type
/// does not handle daylight saving time changes or time zones in general, just like
/// <see cref="DateTime"/>. It should only be used with UTC times to provide accurate results.
/// </summary>
/// <remarks>
/// <para>
/// Durations are usually written in their ISO 8601 form and parsed with <see cref="Parse"/>, e.g.
/// <c>PT15S</c>, <c>PT5M</c>, <c>PT1H</c>, <c>P1D</c>, <c>P1M</c> or <c>P1Y</c>.
/// <see cref="ToString"/> writes that form again.
/// </para>
/// <para>
/// Applied to a local time, the calculations work on the clock time and ignore a change to
/// daylight saving time in between, so adding <c>P1D</c> keeps the time of day. The fixed time
/// series use this on purpose to align daily and monthly slots to local midnight.
/// </para>
/// </remarks>
public partial struct Duration : IEquatable<Duration>
{
	#region Static members

	/// <summary>
	/// Gets a <see cref="Duration"/> that represents a zero-length duration.
	/// </summary>
	public static Duration Zero { get; } = new Duration();

	/// <summary>
	/// Creates a <see cref="Duration"/> from a number of seconds.
	/// </summary>
	/// <param name="seconds">The number of seconds.</param>
	/// <returns>The created <see cref="Duration"/>.</returns>
	public static Duration FromSeconds(double seconds) => new(TimeSpan.FromSeconds(seconds));

	/// <summary>
	/// Creates a <see cref="Duration"/> from a number of minutes.
	/// </summary>
	/// <param name="minutes">The number of minutes.</param>
	/// <returns>The created <see cref="Duration"/>.</returns>
	public static Duration FromMinutes(double minutes) => new(TimeSpan.FromMinutes(minutes));

	/// <summary>
	/// Creates a <see cref="Duration"/> from a number of hours.
	/// </summary>
	/// <param name="hours">The number of hours.</param>
	/// <returns>The created <see cref="Duration"/>.</returns>
	public static Duration FromHours(double hours) => new(TimeSpan.FromHours(hours));

	/// <summary>
	/// Creates a <see cref="Duration"/> from a number of days.
	/// </summary>
	/// <param name="days">The number of days.</param>
	/// <returns>The created <see cref="Duration"/>.</returns>
	public static Duration FromDays(double days) => new(TimeSpan.FromDays(days));

	/// <summary>
	/// Creates a <see cref="Duration"/> from a number of months.
	/// </summary>
	/// <param name="months">The number of months.</param>
	/// <returns>The created <see cref="Duration"/>.</returns>
	public static Duration FromMonths(int months) => new(0, months);

	/// <summary>
	/// Creates a <see cref="Duration"/> from a number of years.
	/// </summary>
	/// <param name="years">The number of years.</param>
	/// <returns>The created <see cref="Duration"/>.</returns>
	public static Duration FromYears(int years) => new(0, years * 12);

	#endregion Static members

	#region Constructors

	/// <summary>
	/// Initializes a new instance of the <see cref="Duration"/> structure with a zero-length
	/// duration.
	/// </summary>
	public Duration()
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="Duration"/> structure from a
	/// <see cref="TimeSpan"/>. Only ticks are set, not months.
	/// </summary>
	/// <param name="timeSpan">The time span that provides the ticks for the duration.</param>
	public Duration(TimeSpan timeSpan)
	{
		Ticks = timeSpan.Ticks;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="Duration"/> structure from a number of ticks.
	/// </summary>
	/// <param name="ticks">The number of ticks in the duration.</param>
	public Duration(long ticks)
	{
		Ticks = ticks;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="Duration"/> structure from a number of ticks
	/// and months.
	/// </summary>
	/// <param name="ticks">The number of ticks in the duration.</param>
	/// <param name="months">The number of months in the duration.</param>
	public Duration(long ticks, int months)
	{
		Ticks = ticks;
		Months = months;
	}

	#endregion Constructors

	#region Parsing

	[GeneratedRegex(@"^(-)?P(?:(-?[0-9]+)Y)?(?:(-?[0-9]+)M)?(?:(-?[0-9]+)D)?(?:T(?:(-?[0-9]+)H)?(?:(-?[0-9]+)M)?(?:(-?[0-9]+(?:[.,][0-9]+)?)S)?)?$", RegexOptions.IgnoreCase)]
	private static partial Regex ParsePattern();

	/// <summary>
	/// Converts the ISO 8601 string representation of a duration to its <see cref="Duration"/>
	/// equivalent.
	/// </summary>
	/// <param name="value">The string to parse.</param>
	/// <returns>The parsed <see cref="Duration"/>.</returns>
	/// <exception cref="FormatException"><paramref name="value"/> is not a valid duration string,
	///   or a component is too large for a duration.</exception>
	public static Duration Parse(string value)
	{
		return TryParse(value, out var duration) ?
			duration :
			throw new FormatException("Invalid duration string.");
	}

	/// <summary>
	/// Tries to convert the ISO 8601 string representation of a duration to its
	/// <see cref="Duration"/> equivalent.
	/// </summary>
	/// <param name="value">The string to parse.</param>
	/// <param name="duration">When this method returns, contains the parsed <see cref="Duration"/>
	///   if the conversion succeeded, or the default value if it failed.</param>
	/// <returns><see langword="true"/> if <paramref name="value"/> was parsed successfully;
	///   otherwise, <see langword="false"/>, also if a component is too large for a
	///   duration.</returns>
	public static bool TryParse(string value, out Duration duration)
	{
		var match = ParsePattern().Match(value);
		if (!match.Success)
		{
			duration = default;
			return false;
		}

		long ticks = 0;
		int months = 0;

		try
		{
			checked
			{
				if (match.Groups[2].Success)
					months += int.Parse(match.Groups[2].ValueSpan) * 12;
				if (match.Groups[3].Success)
					months += int.Parse(match.Groups[3].ValueSpan);
				if (match.Groups[4].Success)
					ticks += int.Parse(match.Groups[4].ValueSpan) * TimeSpan.TicksPerDay;
				if (match.Groups[5].Success)
					ticks += int.Parse(match.Groups[5].ValueSpan) * TimeSpan.TicksPerHour;
				if (match.Groups[6].Success)
					ticks += int.Parse(match.Groups[6].ValueSpan) * TimeSpan.TicksPerMinute;
				if (match.Groups[7].Success)
					ticks += (long)(decimal.Parse(match.Groups[7].Value.Replace(',', '.'), NumberFormatInfo.InvariantInfo) * TimeSpan.TicksPerSecond);

				if (match.Groups[1].Success)
				{
					ticks = -ticks;
					months = -months;
				}
			}
		}
		catch (OverflowException)
		{
			// A component does not fit into the ticks or months of a duration
			duration = default;
			return false;
		}

		duration = new Duration(ticks, months);
		return true;
	}

	#endregion Parsing

	#region Data properties

	/// <summary>
	/// Gets or sets the number of ticks in the duration. This represents all time units smaller
	/// than a month.
	/// </summary>
	public long Ticks { get; set; }

	/// <summary>
	/// Gets or sets the number of months in the duration. Months are handled separately because
	/// they vary in length.
	/// </summary>
	public int Months { get; set; }

	#endregion Data properties

	#region Information properties

	/// <summary>
	/// Gets the smallest <see cref="DurationUnit"/> that is needed to represent this duration
	/// without losing precision, or <see cref="DurationUnit.None"/> if the duration is zero.
	/// </summary>
	public readonly DurationUnit SmallestUnit
	{
		get
		{
			if (Ticks != 0)
			{
				if ((Ticks % TimeSpan.TicksPerMicrosecond) != 0)
					return DurationUnit.Nanoseconds;
				if ((Ticks % TimeSpan.TicksPerMillisecond) != 0)
					return DurationUnit.Microseconds;
				if ((Ticks % TimeSpan.TicksPerSecond) != 0)
					return DurationUnit.Milliseconds;
				if ((Ticks % TimeSpan.TicksPerMinute) != 0)
					return DurationUnit.Seconds;
				if ((Ticks % TimeSpan.TicksPerHour) != 0)
					return DurationUnit.Minutes;
				if ((Ticks % TimeSpan.TicksPerDay) != 0)
					return DurationUnit.Hours;
				return DurationUnit.Days;
			}
			if (Months != 0)
			{
				const int monthsPerYear = 12;
				const int monthsPerDecade = 10 * monthsPerYear;
				const int monthsPerCentury = 100 * monthsPerYear;

				if ((Months % monthsPerYear) != 0)
					return DurationUnit.Months;
				if ((Months % monthsPerDecade) != 0)
					return DurationUnit.Years;
				if ((Months % monthsPerCentury) != 0)
					return DurationUnit.Decades;
				return DurationUnit.Centuries;
			}
			return DurationUnit.None;
		}
	}

	/// <summary>
	/// Gets a value indicating whether any component of the duration (ticks or months) is
	/// negative.
	/// </summary>
	public readonly bool IsAnyNegative => Ticks < 0 || Months < 0;

	/// <summary>
	/// Gets the approximate number of ticks in the duration, assuming that each month has 30 days.
	/// </summary>
	public readonly long ApproxTicks => Ticks + Months * 30 * TimeSpan.TicksPerDay;

	/// <summary>
	/// Gets the approximate <see cref="TimeSpan"/> representation of the duration, assuming that
	/// each month has 30 days.
	/// </summary>
	public readonly TimeSpan ApproxTimeSpan => new(ApproxTicks);

	#endregion Information properties

	#region String formatting

	/// <summary>
	/// Returns the ISO 8601 string representation of the duration.
	/// </summary>
	/// <returns>The ISO 8601 string representation of the duration.</returns>
	public override readonly string ToString()
	{
		int months = Months;
		long ticks = Ticks;
		bool negativeMonths = false;
		bool negativeTicks = false;

		var sb = new StringBuilder();
		if (months < 0 && ticks < 0)
		{
			sb.Append('-');
			months = -months;
			ticks = -ticks;
		}
		sb.Append('P');

		if (months < 0)
		{
			negativeMonths = true;
			months = -months;
		}
		if (ticks < 0)
		{
			negativeTicks = true;
			ticks = -ticks;
		}

		int years = months / 12;
		if (years > 0)
		{
			if (negativeMonths)
				sb.Append('-');
			sb.Append(years).Append('Y');
			months %= 12;
		}
		if (months > 0)
		{
			if (negativeMonths)
				sb.Append('-');
			sb.Append(months).Append('M');
		}
		long days = ticks / TimeSpan.TicksPerDay;
		if (days > 0)
		{
			if (negativeTicks)
				sb.Append('-');
			sb.Append(days).Append('D');
			ticks %= TimeSpan.TicksPerDay;
		}

		if (ticks != 0)
		{
			sb.Append('T');
			long hours = ticks / TimeSpan.TicksPerHour;
			if (hours > 0)
			{
				if (negativeTicks)
					sb.Append('-');
				sb.Append(hours).Append('H');
				ticks %= TimeSpan.TicksPerHour;
			}
			long minutes = ticks / TimeSpan.TicksPerMinute;
			if (minutes > 0)
			{
				if (negativeTicks)
					sb.Append('-');
				sb.Append(minutes).Append('M');
				ticks %= TimeSpan.TicksPerMinute;
			}
			if (ticks > 0)
			{
				if (negativeTicks)
					sb.Append('-');
				long seconds = ticks / TimeSpan.TicksPerSecond;
				sb.Append(seconds);
				ticks %= TimeSpan.TicksPerSecond;
				if (ticks > 0)
				{
					sb.Append('.').Append(ticks.ToString("0000000").TrimEnd('0'));
				}
				sb.Append('S');
			}
		}

		if (Months == 0 && Ticks == 0)
		{
			sb.Append("0D");
		}

		return sb.ToString();
	}

	#endregion String formatting

	#region Alignment

	/// <summary>
	/// Rounds a <see cref="DateTime"/> to the nearest multiple of this duration.
	/// </summary>
	/// <param name="time">The time to round.</param>
	/// <returns>The rounded time.</returns>
	/// <exception cref="InvalidOperationException">The duration is zero, or it has both ticks and
	///   months set.</exception>
	public readonly DateTime Round(DateTime time)
	{
		if (Months == 0)
		{
			if (Ticks == 0)
				throw new InvalidOperationException("Cannot round to a zero-length duration.");

			long floorTicks = time.Ticks / Ticks * Ticks;

			long ceilingTicks = floorTicks;
			if (time.Ticks == ceilingTicks)
				return time;
			else
				ceilingTicks += Ticks;

			long floorDistance = time.Ticks - floorTicks;
			long ceilingDistance = ceilingTicks - time.Ticks;

			if (floorDistance < ceilingDistance)
				return new(floorTicks, time.Kind);
			else
				return new(ceilingTicks, time.Kind);
		}
		else
		{
			if (Ticks != 0)
				throw new InvalidOperationException("Cannot round to duration with ticks and months set.");

			long floorMonths = time.Year * 12 + (time.Month - 1);
			floorMonths = floorMonths / Months * Months;
			var floorTime = new DateTime(
				(int)(floorMonths / 12), (int)(floorMonths % 12) + 1, 1,
				0, 0, 0,
				time.Kind);

			var ceilingTime = floorTime;
			if (ceilingTime == time)
				return time;
			else
				ceilingTime = ceilingTime.AddMonths(Months);

			long floorDistance = time.Ticks - floorTime.Ticks;
			long ceilingDistance = ceilingTime.Ticks - time.Ticks;

			if (floorDistance < ceilingDistance)
				return floorTime;
			else
				return ceilingTime;
		}
	}

	/// <summary>
	/// Rounds a <see cref="DateTime"/> down to the previous multiple of this duration.
	/// </summary>
	/// <param name="time">The time to round down.</param>
	/// <returns>The rounded-down time.</returns>
	/// <remarks>
	/// The multiples are counted from <see cref="DateTime.MinValue"/> (1 January of the year 1,
	/// midnight, a Monday), and for months from January of the year 1. So a duration that divides a
	/// day evenly gives the same times every day, a duration of 7 days starts on Mondays, and
	/// <c>P3M</c> gives calendar quarters. This applies to <see cref="Round"/>,
	/// <see cref="Ceiling"/>, <see cref="IsAligned"/> and the time grid of a fixed time series as
	/// well.
	/// </remarks>
	/// <exception cref="InvalidOperationException">The duration is zero, or it has both ticks and
	///   months set.</exception>
	public readonly DateTime Floor(DateTime time)
	{
		if (Months == 0)
		{
			if (Ticks == 0)
				throw new InvalidOperationException("Cannot round to a zero-length duration.");

			return new(time.Ticks / Ticks * Ticks, time.Kind);
		}
		else
		{
			if (Ticks != 0)
				throw new InvalidOperationException("Cannot round to duration with ticks and months set.");

			long totalMonths = time.Year * 12 + (time.Month - 1);
			totalMonths = totalMonths / Months * Months;
			return new((int)(totalMonths / 12), (int)(totalMonths % 12) + 1, 1, 0, 0, 0, time.Kind);
		}
	}

	/// <summary>
	/// Rounds a <see cref="DateTime"/> up to the next multiple of this duration.
	/// </summary>
	/// <param name="time">The time to round up.</param>
	/// <returns>The rounded-up time.</returns>
	/// <exception cref="InvalidOperationException">The duration is zero, or it has both ticks and
	///   months set.</exception>
	public readonly DateTime Ceiling(DateTime time)
	{
		if (Months == 0)
		{
			if (Ticks == 0)
				throw new InvalidOperationException("Cannot round to a zero-length duration.");

			long truncatedTicks = time.Ticks / Ticks * Ticks;
			if (time.Ticks == truncatedTicks)
				return time;
			else
				return new(truncatedTicks + Ticks, time.Kind);
		}
		else
		{
			if (Ticks != 0)
				throw new InvalidOperationException("Cannot round to duration with ticks and months set.");

			long totalMonths = time.Year * 12 + (time.Month - 1);
			totalMonths = totalMonths / Months * Months;
			var newTime = new DateTime((int)(totalMonths / 12), (int)(totalMonths % 12) + 1, 1, 0, 0, 0, time.Kind);
			if (newTime == time)
				return time;
			else
				return newTime.AddMonths(Months);
		}
	}

	/// <summary>
	/// Determines whether a <see cref="DateTime"/> is aligned to a multiple of this duration.
	/// </summary>
	/// <param name="time">The time to check.</param>
	/// <returns><see langword="true"/> if <paramref name="time"/> is an exact multiple of this
	///   duration; otherwise, <see langword="false"/>.</returns>
	public readonly bool IsAligned(DateTime time)
	{
		return time == Floor(time);
	}

	/// <summary>
	/// Counts the number of duration steps between two aligned <see cref="DateTime"/> values.
	/// </summary>
	/// <param name="a">The start time.</param>
	/// <param name="b">The end time.</param>
	/// <returns>The number of steps from <paramref name="a"/> to <paramref name="b"/>. The value
	///   is positive if <paramref name="b"/> is after <paramref name="a"/> and negative
	///   otherwise.</returns>
	/// <exception cref="ArgumentException">The arguments are not aligned at this duration
	///   interval.</exception>
	public readonly long CountSteps(DateTime a, DateTime b)
	{
		if (a == b)
			return 0;

		if (Months == 0)
		{
			long diff = (b - a).Ticks;
			if (diff % Ticks != 0)
				throw new ArgumentException("Arguments are not aligned at this duration interval.");
			return diff / Ticks;
		}

		long steps = 0;
		if (a < b)
		{
			while (a < b)
			{
				b -= this;
				steps++;
			}
		}
		else if (a > b)
		{
			while (a > b)
			{
				b += this;
				steps--;
			}
		}
		if (a != b)
			throw new ArgumentException("Arguments are not aligned at this duration interval.");
		return steps;
	}

	#endregion Alignment

	#region Equality members

	/// <summary>
	/// Determines whether this duration is equal to another duration.
	/// </summary>
	/// <param name="other">The duration to compare with.</param>
	/// <returns><see langword="true"/> if both durations are equal; otherwise,
	///   <see langword="false"/>.</returns>
	public readonly bool Equals(Duration other) => Ticks == other.Ticks && Months == other.Months;

	/// <summary>
	/// Determines whether this duration is equal to another object.
	/// </summary>
	/// <param name="obj">The object to compare with.</param>
	/// <returns><see langword="true"/> if <paramref name="obj"/> is a <see cref="Duration"/> equal
	///   to this duration; otherwise, <see langword="false"/>.</returns>
	public override readonly bool Equals(object? obj) => obj is Duration duration && Equals(duration);

	/// <summary>
	/// Determines whether two durations are equal.
	/// </summary>
	/// <param name="left">The first duration to compare.</param>
	/// <param name="right">The second duration to compare.</param>
	/// <returns><see langword="true"/> if both durations are equal; otherwise,
	///   <see langword="false"/>.</returns>
	public static bool operator ==(Duration left, Duration right) => left.Equals(right);

	/// <summary>
	/// Determines whether two durations are not equal.
	/// </summary>
	/// <param name="left">The first duration to compare.</param>
	/// <param name="right">The second duration to compare.</param>
	/// <returns><see langword="true"/> if the durations are not equal; otherwise,
	///   <see langword="false"/>.</returns>
	public static bool operator !=(Duration left, Duration right) => !(left == right);

	/// <summary>
	/// Returns the hash code for this duration.
	/// </summary>
	/// <returns>The hash code for this duration.</returns>
	[ExcludeFromCodeCoverage(Justification = "Behaviour not publicly specified")]
	public override readonly int GetHashCode() => HashCode.Combine(Ticks, Months);

	#endregion Equality members

	#region Operators

	/// <summary>
	/// Adds two durations.
	/// </summary>
	/// <param name="a">The first duration.</param>
	/// <param name="b">The second duration.</param>
	/// <returns>The sum of both durations.</returns>
	public static Duration operator +(Duration a, Duration b) =>
		checked(new(a.Ticks + b.Ticks, a.Months + b.Months));

	/// <summary>
	/// Subtracts one duration from another.
	/// </summary>
	/// <param name="a">The duration to subtract from.</param>
	/// <param name="b">The duration to subtract.</param>
	/// <returns>The difference of both durations.</returns>
	public static Duration operator -(Duration a, Duration b) =>
		checked(new(a.Ticks - b.Ticks, a.Months - b.Months));

	/// <summary>
	/// Multiplies a duration by a factor.
	/// </summary>
	/// <param name="duration">The duration to multiply.</param>
	/// <param name="factor">The factor to multiply by.</param>
	/// <returns>The scaled duration.</returns>
	public static Duration operator *(Duration duration, double factor) =>
		checked(new((long)(duration.Ticks * factor), (int)(duration.Months * factor)));

	/// <summary>
	/// Multiplies a duration by a factor.
	/// </summary>
	/// <param name="factor">The factor to multiply by.</param>
	/// <param name="duration">The duration to multiply.</param>
	/// <returns>The scaled duration.</returns>
	public static Duration operator *(double factor, Duration duration) =>
		checked(new((long)(duration.Ticks * factor), (int)(duration.Months * factor)));

	/// <summary>
	/// Divides one duration by another and returns the ratio.
	/// </summary>
	/// <param name="a">The dividend duration.</param>
	/// <param name="b">The divisor duration.</param>
	/// <returns>The ratio of <paramref name="a"/> to <paramref name="b"/>.</returns>
	/// <exception cref="InvalidOperationException">An operand has both months and ticks set, or the
	///   operands are incompatible (one in months, the other in ticks).</exception>
	public static double operator /(Duration a, Duration b)
	{
		if (a.Months != 0 && a.Ticks != 0)
			throw new InvalidOperationException("Left operand has months and ticks set.");
		if (b.Months != 0 && b.Ticks != 0)
			throw new InvalidOperationException("Right operand has months and ticks set.");
		if (a.Months != 0 && b.Ticks != 0 || a.Ticks != 0 && b.Months != 0)
			throw new InvalidOperationException("Operands are incompatible.");

		if (a.Months != 0)
			return (double)a.Months / b.Months;
		else
			return (double)a.Ticks / b.Ticks;
	}

	/// <summary>
	/// Divides a duration by a factor.
	/// </summary>
	/// <param name="duration">The duration to divide.</param>
	/// <param name="divisor">The divisor to divide by.</param>
	/// <returns>The scaled duration.</returns>
	public static Duration operator /(Duration duration, double divisor) =>
		checked(new((long)(duration.Ticks / divisor), (int)(duration.Months / divisor)));

	/// <summary>
	/// Adds a duration to a <see cref="DateTime"/>.
	/// </summary>
	/// <param name="time">The time to add the duration to.</param>
	/// <param name="duration">The duration to add.</param>
	/// <returns>The resulting time.</returns>
	public static DateTime operator +(DateTime time, Duration duration) =>
		duration.Months != 0 ?
			time.AddMonths(duration.Months).AddTicks(duration.Ticks) :
			time.AddTicks(duration.Ticks);

	/// <summary>
	/// Subtracts a duration from a <see cref="DateTime"/>.
	/// </summary>
	/// <param name="time">The time to subtract the duration from.</param>
	/// <param name="duration">The duration to subtract.</param>
	/// <returns>The resulting time.</returns>
	public static DateTime operator -(DateTime time, Duration duration) =>
		duration.Months != 0 ?
			time.AddMonths(-duration.Months).AddTicks(-duration.Ticks) :
			time.AddTicks(-duration.Ticks);

	/// <summary>
	/// Adds a duration to a <see cref="DateTimeOffset"/>.
	/// </summary>
	/// <param name="time">The time to add the duration to.</param>
	/// <param name="duration">The duration to add.</param>
	/// <returns>The resulting time.</returns>
	public static DateTimeOffset operator +(DateTimeOffset time, Duration duration) =>
		time.AddMonths(duration.Months).AddTicks(duration.Ticks);

	/// <summary>
	/// Subtracts a duration from a <see cref="DateTimeOffset"/>.
	/// </summary>
	/// <param name="time">The time to subtract the duration from.</param>
	/// <param name="duration">The duration to subtract.</param>
	/// <returns>The resulting time.</returns>
	public static DateTimeOffset operator -(DateTimeOffset time, Duration duration) =>
		time.AddMonths(-duration.Months).AddTicks(-duration.Ticks);

	/// <summary>
	/// Converts a <see cref="TimeSpan"/> to a <see cref="Duration"/>.
	/// </summary>
	/// <param name="timeSpan">The time span to convert.</param>
	public static explicit operator Duration(TimeSpan timeSpan) => new(timeSpan);

	#endregion Operators

	#region Divisable

	/// <summary>
	/// Determines whether this duration can be evenly divided by a smaller duration.
	/// </summary>
	/// <param name="smallerDuration">The smaller duration to divide by.</param>
	/// <returns><see langword="true"/> if this duration is an integer multiple of
	///   <paramref name="smallerDuration"/>; otherwise, <see langword="false"/>.</returns>
	public readonly bool IsDivisableBy(Duration smallerDuration)
	{
		// Equal is always divisable (results in 1), includes both zero
		if (this == smallerDuration)
			return true;

		// This is empty, can be divided by anything
		if (Ticks == 0 && Months == 0)
			return true;

		// Other is empty, cannot be divided
		if (smallerDuration.Ticks == 0 && smallerDuration.Months == 0)
			return false;

		// Both have no months, may have ticks, compare those
		if (Months == 0 && smallerDuration.Months == 0)
			return Ticks % smallerDuration.Ticks == 0;

		// Both have no ticks, may have months, compare those
		if (Ticks == 0 && smallerDuration.Ticks == 0)
			return Months % smallerDuration.Months == 0;

		// Months can only be divided by anything that one day is divisable by
		if (Months > 0)
			return smallerDuration.Months == 0 && (TimeSpan.TicksPerDay % smallerDuration.Ticks) == 0;

		// Anything else is not divisable
		return false;
	}

	#endregion Divisable
}

/// <summary>
/// Defines the time units that a <see cref="Duration"/> can be expressed in.
/// </summary>
public enum DurationUnit
{
	/// <summary>No unit; used for a zero-length duration.</summary>
	None,
	/// <summary>The nanoseconds unit.</summary>
	Nanoseconds,
	/// <summary>The microseconds unit.</summary>
	Microseconds,
	/// <summary>The milliseconds unit.</summary>
	Milliseconds,
	/// <summary>The seconds unit.</summary>
	Seconds,
	/// <summary>The minutes unit.</summary>
	Minutes,
	/// <summary>The hours unit.</summary>
	Hours,
	/// <summary>The days unit.</summary>
	Days,
	/// <summary>The months unit.</summary>
	Months,
	/// <summary>The years unit.</summary>
	Years,
	/// <summary>The decades unit (tens of years).</summary>
	Decades,
	/// <summary>The centuries unit (hundreds of years).</summary>
	Centuries
}
