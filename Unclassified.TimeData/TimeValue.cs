using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;

namespace Unclassified.TimeData;

/// <summary>
/// Represents a value at a specific time, along with optional minimum and maximum values and flags.
/// This struct is the exchange format for time series records. It is immutable.
/// </summary>
/// <remarks>
/// <para>
/// The time is kept with millisecond resolution; smaller parts of a given time are cut off. A
/// time with <see cref="DateTimeKind.Utc"/> is kept as UTC, any other time as local time, which a
/// time series interprets in its configured <see cref="Storage.TimeSeriesConfig.TimeZone"/>.
/// </para>
/// <para>
/// The <see cref="Flags"/> combine a rating (<see cref="TimeValueFlags.Good"/>,
/// <see cref="TimeValueFlags.Warning"/>, <see cref="TimeValueFlags.Error"/> or
/// <see cref="TimeValueFlags.Missing"/>) with quality marks such as
/// <see cref="TimeValueFlags.Implausible"/>, which aggregations and calculations pass on to their
/// results. A record whose value could not be read is written with the Missing rating rather than
/// left out, so that the gap is visible in the derived series.
/// </para>
/// <para>
/// The default value of the struct is not an empty record; use <see cref="Empty"/> or
/// <see cref="EmptyFor(DateTime)"/>, and test with <see cref="IsEmpty"/>.
/// </para>
/// </remarks>
[DebuggerDisplay("{Time}, {Value}, {Flags}")]
public readonly struct TimeValue : IEquatable<TimeValue>
{
	// The time part of TimeAndFlags, below the flags in the highest byte
	private const ulong TimeMask = 0xffffffffffffff;

	#region Static members

	/// <summary>
	/// An empty record with no time (actually DateTime.MinValue) and no value (actually 0).
	/// This record is used to represent the absence of a record without a specific time.
	/// </summary>
	public static TimeValue Empty { get; } =
		new(DateTime.SpecifyKind(default, DateTimeKind.Utc), default, TimeValueFlags.EmptyRecord);

	/// <summary>
	/// Gets an empty record with the specified time and no value. This record is used to represent
	/// the absence of a record at a specific time. Adding such a record to a time series is the way
	/// to delete a record at a specific time.
	/// </summary>
	/// <param name="time">The time for the empty record.</param>
	/// <returns>An empty record with the specified time.</returns>
	public static TimeValue EmptyFor(DateTime time) => new(time, default, TimeValueFlags.EmptyRecord);

	#endregion Static members

	#region Constructors

	/// <summary>
	/// Initializes a new instance of the <see cref="TimeValue"/> struct with no time (actually
	/// DateTime.MinValue) and no value (actually 0) and the <see cref="TimeValueFlags.EmptyRecord"/>
	/// flag. This is the default constructor but it does not create a meaningful record, so it is
	/// not recommended to use it directly. Instead, use the <see cref="Empty"/> property to get an
	/// empty record.
	/// </summary>
	[Obsolete("Do not use the default constructor. Use the Empty property instead.")]
	public TimeValue()
		: this(DateTime.SpecifyKind(default, DateTimeKind.Utc), 0, 0, 0, TimeValueFlags.EmptyRecord)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="TimeValue"/> struct with no time (actually
	/// DateTime.MinValue) and the specified value (also as minimum and maximum values).
	/// </summary>
	/// <param name="value">The value of the record.</param>
	public TimeValue(double value)
		: this(DateTime.SpecifyKind(default, DateTimeKind.Utc), value, value, value, 0)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="TimeValue"/> struct with no time (actually
	/// DateTime.MinValue) and the specified value (also as minimum and maximum values) and the
	/// specified flags.
	/// </summary>
	/// <param name="value">The value of the record.</param>
	/// <param name="flags">The flags of the record.</param>
	public TimeValue(double value, TimeValueFlags flags)
		: this(DateTime.SpecifyKind(default, DateTimeKind.Utc), value, value, value, flags)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="TimeValue"/> struct with no time (actually
	/// DateTime.MinValue) and the specified value and minimum and maximum values.
	/// </summary>
	/// <param name="value">The value of the record.</param>
	/// <param name="minValue">The minimum value of the record.</param>
	/// <param name="maxValue">The maximum value of the record.</param>
	public TimeValue(double value, double minValue, double maxValue)
		: this(DateTime.SpecifyKind(default, DateTimeKind.Utc), value, minValue, maxValue, 0)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="TimeValue"/> struct with no time (actually
	/// DateTime.MinValue) and the specified value and minimum and maximum values and the specified
	/// flags.
	/// </summary>
	/// <param name="value">The value of the record.</param>
	/// <param name="minValue">The minimum value of the record.</param>
	/// <param name="maxValue">The maximum value of the record.</param>
	/// <param name="flags">The flags of the record.</param>
	public TimeValue(double value, double minValue, double maxValue, TimeValueFlags flags)
		: this(DateTime.SpecifyKind(default, DateTimeKind.Utc), value, minValue, maxValue, flags)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="TimeValue"/> struct with the specified time and
	/// value (also as minimum and maximum values).
	/// </summary>
	/// <param name="time">The time of the record. If the time is not in UTC, the internal
	///   <see cref="TimeValueFlags.Local"/> flag will be set automatically.</param>
	/// <param name="value">The value of the record.</param>
	public TimeValue(DateTime time, double value)
		: this(time, value, value, value, 0)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="TimeValue"/> struct with the specified time and
	/// value (also as minimum and maximum values) and the specified flags.
	/// </summary>
	/// <param name="time">The time of the record. If the time is not in UTC, the internal
	///   <see cref="TimeValueFlags.Local"/> flag will be set automatically.</param>
	/// <param name="value">The value of the record.</param>
	/// <param name="flags">The flags of the record.</param>
	public TimeValue(DateTime time, double value, TimeValueFlags flags)
		: this(time, value, value, value, flags)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="TimeValue"/> struct with the specified time and
	/// value and minimum and maximum values.
	/// </summary>
	/// <param name="time">The time of the record. If the time is not in UTC, the internal
	///   <see cref="TimeValueFlags.Local"/> flag will be set automatically.</param>
	/// <param name="value">The value of the record.</param>
	/// <param name="minValue">The minimum value of the record.</param>
	/// <param name="maxValue">The maximum value of the record.</param>
	public TimeValue(DateTime time, double value, double minValue, double maxValue)
		: this(time, value, minValue, maxValue, 0)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="TimeValue"/> struct with the specified time and
	/// value and minimum and maximum values and the specified flags.
	/// </summary>
	/// <param name="time">The time of the record. If the time is not in UTC, the internal
	///   <see cref="TimeValueFlags.Local"/> flag will be set automatically.</param>
	/// <param name="value">The value of the record.</param>
	/// <param name="minValue">The minimum value of the record.</param>
	/// <param name="maxValue">The maximum value of the record.</param>
	/// <param name="flags">The flags of the record.</param>
	public TimeValue(DateTime time, double value, double minValue, double maxValue, TimeValueFlags flags)
	{
		flags &= ~TimeValueFlags.Local;
		if (time.Kind != DateTimeKind.Utc)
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

	/// <summary>
	/// Gets the time and the flags of the record in the internal representation: the flags in the
	/// highest byte, and the time in milliseconds since <see cref="DateTime.MinValue"/> below them.
	/// </summary>
	/// <remarks>
	/// Use <see cref="Time"/> and <see cref="Flags"/> to read the parts.
	/// </remarks>
	public ulong TimeAndFlags { get; }

	/// <summary>
	/// Gets the value of the record. This is the main value of the record, which is usually the one
	/// used for calculations and display.
	/// </summary>
	public double Value { get; }

	/// <summary>
	/// Gets the minimum value of the record. This is an optional value that can be used to indicate
	/// the minimum source value that was observed during an aggregation interval.
	/// </summary>
	public double MinValue { get; }

	/// <summary>
	/// Gets the maximum value of the record. This is an optional value that can be used to indicate
	/// the maximum source value that was observed during an aggregation interval.
	/// </summary>
	public double MaxValue { get; }

	#endregion Data properties

	#region Access members

	/// <summary>
	/// Gets the time of the record as a <see cref="DateTime"/> value. If the internal
	/// <see cref="TimeValueFlags.Local"/> flag is set, the time is returned as a local time;
	/// otherwise, it is returned as a UTC time.
	/// </summary>
	public DateTime Time => new(
		(long)(TimeAndFlags & TimeMask) * TimeSpan.TicksPerMillisecond,
		(Flags & TimeValueFlags.Local) == TimeValueFlags.Local ? DateTimeKind.Local : DateTimeKind.Utc);

	/// <summary>
	/// Gets all flags of the record, including the rating.
	/// </summary>
	public TimeValueFlags Flags => (TimeValueFlags)(TimeAndFlags >> (8 * 7));

	/// <summary>
	/// Gets all flags of the record, excluding the rating.
	/// </summary>
	public TimeValueFlags FlagsWithoutRating => Flags & ~TimeValueFlags.RatingMask;

	/// <summary>
	/// Gets a value indicating whether the record is marked implausible. This can mean that the
	/// value is outside the expected range, or that the value is not consistent with other values
	/// in the time series.
	/// </summary>
	public bool IsImplausible => (Flags & TimeValueFlags.Implausible) == TimeValueFlags.Implausible;

	/// <summary>
	/// Gets a value indicating whether the record is marked incomplete. This usually means that
	/// some or all of the source values that this record is based on are missing.
	/// </summary>
	public bool IsIncomplete => (Flags & TimeValueFlags.Incomplete) == TimeValueFlags.Incomplete;

	/// <summary>
	/// Gets a value indicating whether the record is marked provisional, i.e. its aggregation
	/// interval is not finished yet and more source values are still expected.
	/// </summary>
	public bool IsProvisional => (Flags & TimeValueFlags.Provisional) == TimeValueFlags.Provisional;

	/// <summary>
	/// Gets only the rating flags of the record.
	/// </summary>
	public TimeValueFlags Rating => Flags & TimeValueFlags.RatingMask;

	/// <summary>
	/// Gets a value indicating whether the record is unrated, i.e. has no rating flags set. This is
	/// the default state of a record.
	/// </summary>
	public bool IsUnrated => Rating == TimeValueFlags.Unrated;

	/// <summary>
	/// Gets a value indicating whether the record is rated as good.
	/// </summary>
	public bool IsGood => Rating == TimeValueFlags.Good;

	/// <summary>
	/// Gets a value indicating whether the record is rated as warning.
	/// </summary>
	public bool IsWarning => Rating == TimeValueFlags.Warning;

	/// <summary>
	/// Gets a value indicating whether the record is rated as error.
	/// </summary>
	public bool IsError => Rating == TimeValueFlags.Error;

	/// <summary>
	/// Gets a value indicating whether the record is rated as missing. This usually means that the
	/// value is not available. Missing values cannot be implausible or incomplete, because they
	/// have no value to be implausible or incomplete.
	/// </summary>
	public bool IsMissing => Rating == TimeValueFlags.Missing;

	/// <summary>
	/// Gets a value indicating whether the record is empty. An empty record does not exist and a
	/// <see cref="TimeValue"/> instance with the <see cref="TimeValueFlags.EmptyRecord"/> flag set
	/// is used as a placeholder, instead of a null value.
	/// </summary>
	public bool IsEmpty => (Flags & TimeValueFlags.EmptyRecord) == TimeValueFlags.EmptyRecord;

	/// <summary>
	/// Returns a string that represents the record, including the time, value and flags.
	/// </summary>
	[ExcludeFromCodeCoverage(Justification = "Localisation-dependent")]
	public override readonly string ToString()
	{
		return $"{Time}, {Value}, {Flags}";
	}

	/// <summary>
	/// Returns a string that represents the record, including the time, value and flags, and
	/// optionally the minimum and maximum values.
	/// </summary>
	/// <param name="withMinMaxValues">If set to <see langword="true"/>, the minimum and maximum
	///   values are included in the string representation.</param>
	[ExcludeFromCodeCoverage(Justification = "Localisation-dependent")]
	public readonly string ToString(bool withMinMaxValues)
	{
		return withMinMaxValues ?
			$"{Time}, {Value} (min {MinValue}, max {MaxValue}), {Flags}" :
			ToString();
	}

	/// <summary>
	/// Returns a new <see cref="TimeValue"/> instance with the time converted to UTC.
	/// </summary>
	/// <param name="timeZone">The time zone to convert from.</param>
	/// <returns>A new <see cref="TimeValue"/> instance with the time converted to UTC.</returns>
	/// <remarks>
	/// A local time that a change to daylight saving time skips is converted at the first valid
	/// local time after it.
	/// </remarks>
	public readonly TimeValue ToUniversalTime(TimeZoneInfo timeZone)
	{
		var time = Time;
		if (time.Kind != DateTimeKind.Utc)
			time = TimeZoneConversion.ToUniversalTime(time, timeZone);
		return new TimeValue(time, Value, MinValue, MaxValue, Flags);
	}

	/// <summary>
	/// Returns a new <see cref="TimeValue"/> instance with the time converted to local time.
	/// </summary>
	/// <param name="timeZone">The time zone to convert to.</param>
	/// <returns>A new <see cref="TimeValue"/> instance with the time converted to local time.</returns>
	/// <remarks>
	/// The moment of a change to daylight saving time is converted to the start of the skipped
	/// local times, so that a slot starting at a skipped time keeps its local slot time.
	/// </remarks>
	public readonly TimeValue ToLocalTime(TimeZoneInfo timeZone)
	{
		var time = Time;
		if (time.Kind == DateTimeKind.Utc)
			time = DateTime.SpecifyKind(TimeZoneConversion.ToLocalTime(time, timeZone), DateTimeKind.Local);
		return new TimeValue(time, Value, MinValue, MaxValue, Flags);
	}

	/// <summary>
	/// Validates the record by checking that the value, minimum value and maximum value are not NaN
	/// or infinity, and that a Missing-rated record does not have other flags that would qualify a
	/// value because there is none.
	/// </summary>
	/// <exception cref="InvalidOperationException">The record is invalid.</exception>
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

	/// <summary>
	/// Determines whether the specified <see cref="TimeValue"/> is equal to the current
	/// <see cref="TimeValue"/>.
	/// </summary>
	/// <param name="other">The <see cref="TimeValue"/> to compare with the current
	///   <see cref="TimeValue"/>.</param>
	/// <returns><see langword="true"/> if the specified <see cref="TimeValue"/> is equal to the
	///   current <see cref="TimeValue"/>; otherwise, <see langword="false"/>.</returns>
	/// <remarks>
	/// Two <see cref="TimeValue"/> instances are considered equal if they have the same time,
	/// flags, value, minimum and maximum, or if they are both empty records with the same time.
	/// </remarks>
	public readonly bool Equals(TimeValue other) =>
		IsEmpty && other.IsEmpty && Time == other.Time ||
		TimeAndFlags == other.TimeAndFlags &&
		Value == other.Value &&
		MinValue == other.MinValue &&
		MaxValue == other.MaxValue;

	/// <summary>
	/// Determines whether the specified object is a <see cref="TimeValue"/> equal to the current
	/// <see cref="TimeValue"/>, as defined by <see cref="Equals(TimeValue)"/>.
	/// </summary>
	/// <param name="obj">The object to compare with the current <see cref="TimeValue"/>.</param>
	/// <returns><see langword="true"/> if <paramref name="obj"/> is an equal
	///   <see cref="TimeValue"/>; otherwise, <see langword="false"/>.</returns>
	public override readonly bool Equals(object? obj) => obj is TimeValue timeValue && Equals(timeValue);

	/// <summary>
	/// Determines whether two records are equal, as defined by <see cref="Equals(TimeValue)"/>.
	/// </summary>
	/// <param name="left">The first record.</param>
	/// <param name="right">The second record.</param>
	/// <returns><see langword="true"/> if both records are equal; otherwise,
	///   <see langword="false"/>.</returns>
	public static bool operator ==(TimeValue left, TimeValue right) => left.Equals(right);

	/// <summary>
	/// Determines whether two records are not equal, as defined by <see cref="Equals(TimeValue)"/>.
	/// </summary>
	/// <param name="left">The first record.</param>
	/// <param name="right">The second record.</param>
	/// <returns><see langword="true"/> if the records are not equal; otherwise,
	///   <see langword="false"/>.</returns>
	public static bool operator !=(TimeValue left, TimeValue right) => !(left == right);

	/// <summary>
	/// Returns a hash code that is the same for all records that <see cref="Equals(TimeValue)"/>
	/// considers equal.
	/// </summary>
	/// <remarks>
	/// An empty record is hashed by its time alone, without the flags, because all empty records
	/// with the same time are equal.
	/// </remarks>
	public override readonly int GetHashCode() =>
		IsEmpty ?
			(TimeAndFlags & TimeMask).GetHashCode() :
			TimeAndFlags.GetHashCode();

	#endregion Equality members
}
