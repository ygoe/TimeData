using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;

namespace Unclassified.TimeData;

[DebuggerDisplay("{Time}, {Value}, {Flags}")]
public readonly struct TimeValue : IEquatable<TimeValue>
{
	#region Static members

	public static TimeValue Empty { get; } = new(default, default, TimeValueFlags.EmptyRecord);

	public static TimeValue EmptyFor(DateTime time) => new(time, default, TimeValueFlags.EmptyRecord);

	#endregion Static members

	#region Constructors

	public TimeValue()
		: this(DateTime.SpecifyKind(default, DateTimeKind.Utc), 0, 0, 0, TimeValueFlags.EmptyRecord)
	{
	}

	public TimeValue(double value)
		: this(DateTime.SpecifyKind(default, DateTimeKind.Utc), value, value, value, 0)
	{
	}

	public TimeValue(double value, TimeValueFlags flags)
		: this(DateTime.SpecifyKind(default, DateTimeKind.Utc), value, value, value, flags)
	{
	}

	public TimeValue(double value, double minValue, double maxValue)
		: this(DateTime.SpecifyKind(default, DateTimeKind.Utc), value, minValue, maxValue, 0)
	{
	}

	public TimeValue(double value, double minValue, double maxValue, TimeValueFlags flags)
		: this(DateTime.SpecifyKind(default, DateTimeKind.Utc), value, minValue, maxValue, flags)
	{
	}

	public TimeValue(DateTime time, double value)
		: this(time, value, value, value, 0)
	{
	}

	public TimeValue(DateTime time, double value, TimeValueFlags flags)
		: this(time, value, value, value, flags)
	{
	}

	public TimeValue(DateTime time, double value, double minValue, double maxValue)
		: this(time, value, minValue, maxValue, 0)
	{
	}

	public TimeValue(DateTime time, double value, double minValue, double maxValue, TimeValueFlags flags)
	{
		flags &= ~TimeValueFlags.Local;
		if (time.Kind != DateTimeKind.Utc && flags != TimeValueFlags.EmptyRecord)
			flags |= TimeValueFlags.Local;

		ulong timeMilliseconds = (ulong)(time.Ticks / TimeSpan.TicksPerMillisecond);
		ulong flagsValue = (ulong)(byte)flags << (8 * 7);
		TimeAndFlags = flagsValue | timeMilliseconds;

		Value = value;
		MinValue = minValue;
		MaxValue = maxValue;
	}

	#endregion Constructors

	#region Data properties

	public ulong TimeAndFlags { get; }

	public double Value { get; }

	public double MinValue { get; }

	public double MaxValue { get; }

	#endregion Data properties

	#region Access members

	public DateTime Time => new(
		(long)(TimeAndFlags & 0xffffffffffffff) * TimeSpan.TicksPerMillisecond,
		(Flags & TimeValueFlags.Local) == TimeValueFlags.Local ? DateTimeKind.Local : DateTimeKind.Utc);

	/// <summary>
	/// Gets all flags of the record, including the rating.
	/// </summary>
	public TimeValueFlags Flags => (TimeValueFlags)(TimeAndFlags >> (8 * 7));

	/// <summary>
	/// Gets all flags of the record, including the rating.
	/// </summary>
	public TimeValueFlags FlagsWithoutRating => Flags & ~TimeValueFlags.RatingMask;

	public bool IsImplausible => (Flags & TimeValueFlags.Implausible) == TimeValueFlags.Implausible;

	public bool IsIncomplete => (Flags & TimeValueFlags.Incomplete) == TimeValueFlags.Incomplete;

	/// <summary>
	/// Gets only the rating flags of the record.
	/// </summary>
	public TimeValueFlags Rating => Flags & TimeValueFlags.RatingMask;

	public bool IsUnrated => Rating == TimeValueFlags.Unrated;

	public bool IsGood => Rating == TimeValueFlags.Good;

	public bool IsWarning => Rating == TimeValueFlags.Warning;

	public bool IsError => Rating == TimeValueFlags.Error;

	public bool IsMissing => Rating == TimeValueFlags.Missing;

	public bool IsEmpty => (Flags & TimeValueFlags.EmptyRecord) == TimeValueFlags.EmptyRecord;

	[ExcludeFromCodeCoverage(Justification = "Localisation-dependent")]
	public override readonly string ToString()
	{
		return $"{Time}, {Value}, {Flags}";
	}

	[ExcludeFromCodeCoverage(Justification = "Localisation-dependent")]
	public readonly string ToString(bool withMinMaxValues)
	{
		return withMinMaxValues ?
			$"{Time}, {Value} (min {MinValue}, max {MaxValue}), {Flags}" :
			ToString();
	}

	public readonly TimeValue ToUniversalTime(TimeZoneInfo timeZone)
	{
		var time = Time;
		if (time.Kind != DateTimeKind.Utc)
			time = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(time, DateTimeKind.Unspecified), timeZone);
		return new TimeValue(time, Value, MinValue, MaxValue, Flags);
	}

	public readonly TimeValue ToLocalTime(TimeZoneInfo timeZone)
	{
		var time = Time;
		if (time.Kind == DateTimeKind.Utc)
			time = DateTime.SpecifyKind(TimeZoneInfo.ConvertTimeFromUtc(time, timeZone), DateTimeKind.Local);
		return new TimeValue(time, Value, MinValue, MaxValue, Flags);
	}

	public readonly void Validate()
	{
		if (double.IsNaN(Value) || double.IsInfinity(Value))
			throw new InvalidOperationException("The value is not a number.");
		if (double.IsNaN(MinValue) || double.IsInfinity(MinValue))
			throw new InvalidOperationException("The minimum value is not a number.");
		if (double.IsNaN(MaxValue) || double.IsInfinity(MaxValue))
			throw new InvalidOperationException("The maximum value is not a number.");
		if (IsMissing)
		{
			if (IsImplausible || IsIncomplete)
				throw new InvalidOperationException("Missing values cannot also be implausible or incomplete.");
		}
	}

	#endregion Access members

	#region Equality members

	public readonly bool Equals(TimeValue other) =>
		IsEmpty && other.IsEmpty && Time == other.Time ||
		TimeAndFlags == other.TimeAndFlags &&
		Value == other.Value &&
		MinValue == other.MinValue &&
		MaxValue == other.MaxValue;

	public override readonly bool Equals(object? obj) => obj is TimeValue timeValue && Equals(timeValue);

	public static bool operator ==(TimeValue left, TimeValue right) => left.Equals(right);

	public static bool operator !=(TimeValue left, TimeValue right) => !(left == right);

	[ExcludeFromCodeCoverage(Justification = "Behaviour not publicly specified")]
	public override readonly int GetHashCode() => TimeAndFlags.GetHashCode();

	#endregion Equality members
}
