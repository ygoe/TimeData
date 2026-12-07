using Unclassified.TimeData.Storage;

namespace Unclassified.TimeData.UnitTests.Storage;

/// <summary>
/// Tests for the dependency graph of <see cref="TimeSeries"/> that processors register their
/// source-to-destination edges on.
/// </summary>
/// <remarks>
/// The graph belongs to the <see cref="TimeSeries"/> base class, so the tests use in-memory series
/// as the cheapest implementation.
/// </remarks>
[TestClass]
public class TimeSeriesGraphShould
{
	private static readonly TimeSeriesConfig dailyConfig = new()
	{
		Interval = Duration.Parse("P1D"),
		Length = Duration.Parse("P31D")
	};

	/// <summary>
	/// Checks that two paths between the same series are accepted, as they form no cycle.
	/// </summary>
	[TestMethod]
	public void AllowDiamondDependencyWithoutCycle()
	{
		using var a = new MemoryFlexibleTimeSeries("A", dailyConfig);
		using var b = new MemoryFlexibleTimeSeries("B", dailyConfig);
		using var c = new MemoryFlexibleTimeSeries("C", dailyConfig);
		using var d = new MemoryFlexibleTimeSeries("D", dailyConfig);
		a.ConnectDownstream(b);
		a.ConnectDownstream(c);
		b.ConnectDownstream(d);

		// Two paths from A to D but no cycle
		c.ConnectDownstream(d);
	}

	/// <summary>
	/// Checks that an edge refused as a cycle is accepted once the conflicting edge is disconnected.
	/// </summary>
	[TestMethod]
	public void AllowDependencyEdgeAfterTheConflictingOneIsRemoved()
	{
		using var a = new MemoryFlexibleTimeSeries("A", dailyConfig);
		using var b = new MemoryFlexibleTimeSeries("B", dailyConfig);
		a.ConnectDownstream(b);
		Assert.ThrowsExactly<CyclicSeriesDependencyException>(() => b.ConnectDownstream(a));

		a.DisconnectDownstream(b);

		// The conflicting edge is gone, so the reverse edge is now acyclic
		b.ConnectDownstream(a);
	}

	/// <summary>
	/// Checks that an edge registered twice stays in the graph until both registrations are
	/// disconnected.
	/// </summary>
	[TestMethod]
	public void KeepDependencyEdgeUntilAllRegistrationsAreRemoved()
	{
		using var a = new MemoryFlexibleTimeSeries("A", dailyConfig);
		using var b = new MemoryFlexibleTimeSeries("B", dailyConfig);
		// Two processors form the same A -> B edge
		a.ConnectDownstream(b);
		a.ConnectDownstream(b);

		a.DisconnectDownstream(b);

		// One registration remains, so the edge still stands and B -> A is still a cycle
		Assert.ThrowsExactly<CyclicSeriesDependencyException>(() => b.ConnectDownstream(a));
		a.DisconnectDownstream(b);
		b.ConnectDownstream(a);
	}
}
