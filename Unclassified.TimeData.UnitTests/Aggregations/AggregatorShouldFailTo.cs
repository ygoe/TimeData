using Unclassified.TimeData.Aggregations;
using Unclassified.TimeData.Storage;

namespace Unclassified.TimeData.UnitTests.Aggregations;

/// <summary>
/// Shows how the abstract <see cref="Aggregator"/> base class rejects invalid wiring.
/// </summary>
[TestClass]
public class AggregatorShouldFailTo
{
	/// <summary>
	/// Wiring two aggregators so their destinations feed back into each other's source is a
	/// dependency cycle. It must be refused when the second aggregator goes live in
	/// <see cref="Aggregator.Initialize"/>, before any record propagates through the new edge, rather
	/// than deadlocking or overflowing the stack once data flows.
	/// </summary>
	[TestMethod]
	public void InitializeWiringThatFormsDependencyCycle()
	{
		using var tempDir = new TempDirectory();
		var config = SeriesFixture.DefaultHourlyDestConfig();
		using var seriesA = new FileFixedTimeSeries(tempDir.FullName, "A", config);
		using var seriesB = new FileFixedTimeSeries(tempDir.FullName, "B", config);

		using var aggAB = new AverageAggregator(seriesA, seriesB);
		using var aggBA = new AverageAggregator(seriesB, seriesA);

		// A -> B goes live cleanly; B -> A closes the cycle and is refused
		aggAB.Initialize();
		var ex = Assert.ThrowsExactly<CyclicSeriesDependencyException>(() => aggBA.Initialize());
		CollectionAssert.AreEqual(new[] { seriesB, seriesA, seriesB }, ex.Cycle.ToArray());
	}
}
