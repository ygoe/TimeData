using Unclassified.TimeData.Storage;

namespace Unclassified.TimeData;

/// <summary>
/// Flags that can be set on a <see cref="TimeValue"/>.
/// </summary>
[Flags]
public enum TimeValueFlags : byte
{
	/// <summary>
	/// The value has not been rated. This is the default.
	/// </summary>
	Unrated = 0b000,

	/// <summary>
	/// The value has been rated as good.
	/// </summary>
	Good = 0b001,

	/// <summary>
	/// The value has been rated as a warning.
	/// </summary>
	Warning = 0b010,

	/// <summary>
	/// The value has been rated as an error.
	/// </summary>
	Error = 0b011,

	/// <summary>
	/// The value has been detected as missing.
	/// </summary>
	Missing = 0b101,

	/// <summary>
	/// This bitmask can be used to extract the value rating from the flags.
	/// </summary>
	RatingMask = 0b111,

	/// <summary>
	/// Indicates an empty and unused record slot in a <see cref="FileFixedTimeSeries"/> file. This is
	/// not a rating indication even if it matches the <see cref="RatingMask"/>.
	/// </summary>
	EmptyRecord = RatingMask,

	/// <summary>
	/// The value has been considered implausible and should not be used in aggregations or other
	/// derived series.
	/// </summary>
	Implausible = 0b1000,
	// TODO: Change Aggregations to consider these values as Missing, add tests

	/// <summary>
	/// The aggregated value is incomplete because some source values were missing or were excluded
	/// from the aggregation.
	/// </summary>
	Incomplete = 0b1_0000,

	/// <summary>
	/// The aggregated value is provisional because the aggregation interval is not finished yet and
	/// more source records are still expected.
	/// </summary>
	Provisional = 0b10_0000,

	/// <summary>
	/// The time in this record is in a local time zone. This flag should never be saved to the
	/// file, it is only used in memory for time zone conversion.
	/// </summary>
	Local = 0b1000_0000
}
