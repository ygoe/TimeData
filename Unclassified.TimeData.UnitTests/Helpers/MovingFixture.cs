using Unclassified.TimeData.Storage;

namespace Unclassified.TimeData.UnitTests.Helpers;

/// <summary>
/// Sets up an in-memory fixed-grid source and destination plus helpers for moving-aggregator tests.
/// Slots are addressed by integer index: slot <c>i</c> is at <c>Anchor + i * sourceInterval</c>, so a
/// test reads like "add slots 0..4, tick at slot 5, assert dest at slot 5". The destination uses the
/// same grid as the source.
/// </summary>
internal sealed class MovingFixture : IDisposable
{
	public DateTime Anchor { get; } = TestHelper.TestAnchorDate;

	public Duration SourceInterval { get; }

	public MemoryFixedTimeSeries Source { get; }

	public MemoryFixedTimeSeries Dest { get; }

	public MovingFixture(Duration sourceInterval, Duration window, bool hasMinMax = false)
	{
		SourceInterval = sourceInterval;
		// Keep the whole window plus a generous margin of slots so tests can add records well past the
		// window and tick ahead without the ring evicting data under test
		var length = window + sourceInterval * 12;
		var sourceConfig = new TimeSeriesConfig
		{
			StorageType = TimeSeriesStorageType.Float64,
			Interval = sourceInterval,
			Length = length,
			HasMinMaxValues = hasMinMax,
		};
		Source = new MemoryFixedTimeSeries("", "src", sourceConfig);
		var destConfig = new TimeSeriesConfig
		{
			StorageType = TimeSeriesStorageType.Float64,
			Interval = sourceInterval,
			Length = length,
			HasMinMaxValues = hasMinMax,
		};
		Dest = new MemoryFixedTimeSeries("", "dst", destConfig);
	}

	public DateTime At(int slot) => Anchor + SourceInterval * slot;

	public void Add(int slot, double value, TimeValueFlags flags = default) =>
		Source.AddOrUpdate(new TimeValue(At(slot), value, flags));

	public void AddMinMax(int slot, double value, double minValue, double maxValue, TimeValueFlags flags = default) =>
		Source.AddOrUpdate(new TimeValue(At(slot), value, minValue, maxValue, flags));

	public TimeValue DestAt(int slot) => Dest.Get(At(slot));

	public void Dispose()
	{
		Source.Dispose();
		Dest.Dispose();
	}
}
