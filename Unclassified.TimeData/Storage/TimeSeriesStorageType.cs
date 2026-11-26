namespace Unclassified.TimeData.Storage;

/// <summary>
/// Defines the storage type for time series data. This enum is used to specify the data type of the
/// values stored in a time series, allowing for efficient storage and retrieval of time series data
/// with different precision and range requirements.
/// </summary>
public enum TimeSeriesStorageType : byte
{
	/// <summary>No specific storage type is defined. This is the default value.</summary>
	None,
	/// <summary>8-bit signed integer storage type.</summary>
	Int8,
	/// <summary>16-bit signed integer storage type.</summary>
	Int16,
	/// <summary>32-bit signed integer storage type.</summary>
	Int32,
	/// <summary>16-bit floating-point storage type (half precision).</summary>
	Float16,
	/// <summary>32-bit floating-point storage type (single precision).</summary>
	Float32,
	/// <summary>64-bit floating-point storage type (double precision).</summary>
	Float64
}
