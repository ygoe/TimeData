using Unclassified.TimeData.Aggregations;
using Unclassified.TimeData.Storage;

namespace Unclassified.TimeData.UnitTests.Aggregations;

/// <summary>
/// Shows how all moving aggregators reject an invalid window or destination, exercised through
/// <see cref="MovingSumAggregator"/>.
/// </summary>
[TestClass]
public class MovingAggregatorShouldFailTo
{
	[TestMethod]
	public void ConstructWithWindowNotDivisibleByInterval()
	{
		var fiveMinutes = Duration.Parse("PT5M");
		using var f = new MovingFixture(Duration.Parse("PT2M"), fiveMinutes);

		Assert.ThrowsExactly<ArgumentException>(() =>
			new MovingSumAggregator(f.Source, f.Dest, fiveMinutes));
	}

	[TestMethod]
	[DataRow("PT5M")]
	[DataRow("PT30S")]
	public void ConstructWithDifferentDestinationInterval(string destInterval)
	{
		var window = Duration.Parse("PT5M");
		using var f = new MovingFixture(Duration.Parse("PT1M"), window);
		var destConfig = new TimeSeriesConfig
		{
			StorageType = TimeSeriesStorageType.Float64,
			Interval = Duration.Parse(destInterval),
			Length = Duration.Parse("PT1H"),
		};
		using var dest = new MemoryFixedTimeSeries("dst", destConfig);

		Assert.ThrowsExactly<ArgumentException>(() =>
			new MovingSumAggregator(f.Source, dest, window));
	}
}
