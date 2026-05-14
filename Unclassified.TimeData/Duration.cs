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
public partial struct Duration : IEquatable<Duration>
{
	#region Static members

	public static Duration Zero { get; } = new Duration();

	public static Duration FromSeconds(double seconds) => new(TimeSpan.FromSeconds(seconds));

	public static Duration FromMinutes(double minutes) => new(TimeSpan.FromMinutes(minutes));

	public static Duration FromHours(double hours) => new(TimeSpan.FromHours(hours));

	public static Duration FromDays(double days) => new(TimeSpan.FromDays(days));

	public static Duration FromMonths(int months) => new(0, months);

	public static Duration FromYears(int years) => new(0, years * 12);

	#endregion Static members

	#region Constructors

	public Duration()
	{
	}

	public Duration(TimeSpan timeSpan)
	{
		Ticks = timeSpan.Ticks;
	}

	public Duration(long ticks)
	{
		Ticks = ticks;
	}

	public Duration(long ticks, int months)
	{
		Ticks = ticks;
		Months = months;
	}

	#endregion Constructors

	#region Parsing

	[GeneratedRegex(@"^(-)?P(?:(-?[0-9]+)Y)?(?:(-?[0-9]+)M)?(?:(-?[0-9]+)D)?(?:T(?:(-?[0-9]+)H)?(?:(-?[0-9]+)M)?(?:(-?[0-9]+(?:[.,][0-9]+)?)S)?)?$", RegexOptions.IgnoreCase)]
	private static partial Regex ParsePattern();

	public static Duration Parse(string value)
	{
		return TryParse(value, out var duration) ?
			duration :
			throw new FormatException("Invalid duration string.");
	}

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

		duration = new Duration(ticks, months);
		return true;
	}

	#endregion Parsing

	#region Data properties

	public long Ticks { get; set; }

	public int Months { get; set; }

	#endregion Data properties

	#region Information properties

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

	public readonly bool IsAnyNegative => Ticks < 0 || Months < 0;

	#endregion Information properties

	#region String formatting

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
			var floorTime = new DateTime((int)(floorMonths / 12), (int)(floorMonths % 12) + 1, 1);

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

	public readonly bool IsAligned(DateTime time)
	{
		return time == Floor(time);
	}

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

	public readonly bool Equals(Duration other) => Ticks == other.Ticks && Months == other.Months;

	public override readonly bool Equals(object? obj) => obj is Duration duration && Equals(duration);

	public static bool operator ==(Duration left, Duration right) => left.Equals(right);

	public static bool operator !=(Duration left, Duration right) => !(left == right);

	[ExcludeFromCodeCoverage(Justification = "Behaviour not publicly specified")]
	public override readonly int GetHashCode() => HashCode.Combine(Ticks, Months);

	#endregion Equality members

	#region Operators

	public static Duration operator +(Duration a, Duration b) =>
		checked(new(a.Ticks + b.Ticks, a.Months + b.Months));

	public static Duration operator -(Duration a, Duration b) =>
		checked(new(a.Ticks - b.Ticks, a.Months - b.Months));

	public static Duration operator *(Duration duration, double factor) =>
		checked(new((long)(duration.Ticks * factor), (int)(duration.Months * factor)));

	public static Duration operator *(double factor, Duration duration) =>
		checked(new((long)(duration.Ticks * factor), (int)(duration.Months * factor)));

	public static double operator /(Duration a, Duration b)
	{
		if (a.Months != 0 && a.Ticks != 0)
			throw new InvalidOperationException("Left operand has months and ticks set.");
		if (b.Months != 0 && b.Ticks != 0)
			throw new InvalidOperationException("Right operand has months and ticks set.");
		if (a.Months != 0 && b.Ticks != 0 || a.Ticks != 0 && b.Months != 0)
			throw new InvalidOperationException("Operands are incompatible.");

		if (a.Months != 0)
			return a.Months / b.Months;
		else
			return a.Ticks / b.Ticks;
	}

	public static DateTime operator +(DateTime time, Duration duration) =>
		duration.Months != 0 ?
			time.AddMonths(duration.Months).AddTicks(duration.Ticks) :
			time.AddTicks(duration.Ticks);

	public static DateTime operator -(DateTime time, Duration duration) =>
		duration.Months != 0 ?
			time.AddMonths(-duration.Months).AddTicks(-duration.Ticks) :
			time.AddTicks(-duration.Ticks);

	public static DateTimeOffset operator +(DateTimeOffset time, Duration duration) =>
		time.AddMonths(duration.Months).AddTicks(duration.Ticks);

	public static DateTimeOffset operator -(DateTimeOffset time, Duration duration) =>
		time.AddMonths(-duration.Months).AddTicks(-duration.Ticks);

	public static explicit operator Duration(TimeSpan timeSpan) => new(timeSpan);

	#endregion Operators

	#region Divisable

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

public enum DurationUnit
{
	None,
	Nanoseconds,
	Microseconds,
	Milliseconds,
	Seconds,
	Minutes,
	Hours,
	Days,
	Months,
	Years,
	Decades,
	Centuries
}
