using Unclassified.TimeData.Storage;

namespace Unclassified.TimeData.UnitTests.TestSupport;

/// <summary>
/// A <see cref="FileFlexibleTimeSeries"/> that counts how often its read methods are called. Used to
/// verify optimizations whose effect is not visible in the output but only in how much work was
/// done, e.g. that an aggregator skips an empty gap instead of querying the source once per
/// interval. Call <see cref="ResetCounts"/> right before the operation under test to ignore the
/// setup calls.
/// </summary>
internal sealed class CountingFlexibleTimeSeries : FileFlexibleTimeSeries
{
	public CountingFlexibleTimeSeries(
		string directory,
		string fileNamePrefix,
		TimeSeriesConfig createConfig,
		TimeProvider timeProvider)
		: base(directory, fileNamePrefix, createConfig, timeProvider: timeProvider)
	{
	}

	/// <summary>Gets the number of <see cref="GetRange"/> calls since the last reset.</summary>
	public int GetRangeCallCount { get; private set; }

	/// <summary>Gets the number of <see cref="GetLatest"/> calls since the last reset.</summary>
	public int GetLatestCallCount { get; private set; }

	/// <summary>Gets the number of <see cref="GetFirst"/> calls since the last reset.</summary>
	public int GetFirstCallCount { get; private set; }

	/// <summary>Resets all call counters to zero.</summary>
	public void ResetCounts()
	{
		GetRangeCallCount = 0;
		GetLatestCallCount = 0;
		GetFirstCallCount = 0;
	}

	public override IEnumerable<TimeValue> GetRange(DateTime startTime, DateTime endTime)
	{
		GetRangeCallCount++;
		return base.GetRange(startTime, endTime);
	}

	public override IEnumerable<TimeValue> GetLatest(DateTime upToTime, int count)
	{
		GetLatestCallCount++;
		return base.GetLatest(upToTime, count);
	}

	public override IEnumerable<TimeValue> GetFirst(DateTime fromTime, int count)
	{
		GetFirstCallCount++;
		return base.GetFirst(fromTime, count);
	}
}
