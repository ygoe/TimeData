namespace Unclassified.TimeData.Storage;

/// <summary>
/// Base class for a time series that stores records at arbitrary times. Concrete implementations
/// differ only in where the records are kept: <see cref="FileFlexibleTimeSeries"/> persists them in
/// one file per <see cref="TimeSeriesConfig.Interval"/>, <see cref="MemoryFlexibleTimeSeries"/>
/// keeps them in a volatile sorted list.
/// </summary>
/// <remarks>
/// Use this type where any flexible series is accepted, like the destination of a
/// <see cref="Calculations.ContinuousDurationCalculation"/>. File maintenance such as purging and
/// optimizing stays on <see cref="FileFlexibleTimeSeries"/>.
/// </remarks>
public abstract class FlexibleTimeSeries : TimeSeries
{
	/// <summary>
	/// Initializes a new instance of the <see cref="FlexibleTimeSeries"/> class.
	/// </summary>
	/// <param name="directory">The directory the series is stored in.</param>
	/// <param name="fileNamePrefix">The file name prefix of the series.</param>
	protected FlexibleTimeSeries(string directory, string fileNamePrefix)
		: base(directory, fileNamePrefix)
	{
	}
}
