using Unclassified.TimeData.Storage;

namespace Unclassified.TimeData.UnitTests.Storage;

/// <summary>
/// Failure tests for the dependency graph of <see cref="TimeSeries"/>.
/// </summary>
/// <remarks>
/// The graph belongs to the <see cref="TimeSeries"/> base class, so the tests use in-memory series
/// as the cheapest implementation.
/// </remarks>
[TestClass]
public class TimeSeriesGraphShouldFailTo
{
	private static readonly TimeSeriesConfig dailyConfig = new()
	{
		Interval = Duration.Parse("P1D"),
		Length = Duration.Parse("P31D")
	};

	[TestMethod]
	public void ConnectDownstreamToItself()
	{
		using var a = new MemoryFlexibleTimeSeries("A", dailyConfig);

		var ex = Assert.ThrowsExactly<CyclicSeriesDependencyException>(() => a.ConnectDownstream(a));

		CollectionAssert.AreEqual(new[] { a, a }, ex.Cycle.ToArray());
	}

	[TestMethod]
	public void ConnectDownstreamEdgeThatClosesLongerCycle()
	{
		using var a = new MemoryFlexibleTimeSeries("A", dailyConfig);
		using var b = new MemoryFlexibleTimeSeries("B", dailyConfig);
		using var c = new MemoryFlexibleTimeSeries("C", dailyConfig);
		a.ConnectDownstream(b);
		b.ConnectDownstream(c);

		// C -> A closes A -> B -> C -> A
		var ex = Assert.ThrowsExactly<CyclicSeriesDependencyException>(() => c.ConnectDownstream(a));

		CollectionAssert.AreEqual(new[] { c, a, b, c }, ex.Cycle.ToArray());
	}
}
