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

	/// <summary>
	/// Checks that connecting a series downstream of itself throws a
	/// <see cref="CyclicSeriesDependencyException"/> with the one-edge cycle.
	/// </summary>
	[TestMethod]
	public void ConnectDownstreamToItself()
	{
		using var a = new MemoryFlexibleTimeSeries("A", dailyConfig);

		var ex = Assert.ThrowsExactly<CyclicSeriesDependencyException>(() => a.ConnectDownstream(a));

		Assert.AreSequenceEqual([a, a], ex.Cycle);
	}

	/// <summary>
	/// Checks that an edge closing a cycle over several series throws a
	/// <see cref="CyclicSeriesDependencyException"/> with the whole cycle, starting at the new edge.
	/// </summary>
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

		Assert.AreSequenceEqual([c, a, b, c], ex.Cycle);
	}
}
