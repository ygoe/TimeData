namespace Unclassified.TimeData.Storage;

/// <summary>
/// The exception that is thrown when a time series would depend, directly or transitively, on
/// itself. This happens either when an aggregator or calculation is wired so that its destination
/// feeds back into one of its sources, or when adding a record re-enters a series that is still
/// propagating an earlier record on the same call chain.
/// </summary>
/// <remarks>
/// Such a back-edge is an unsupported wiring mistake (see the thread-safety notes for
/// <see cref="TimeSeries"/>). It is rejected up front when the aggregator or calculation goes live,
/// before any record flows through the new edge, by a reachability check over the series graph. A
/// runtime backstop additionally catches a cycle formed outside that graph (e.g. through a raw
/// <see cref="TimeSeries.RecordAdded"/> handler): it turns what would otherwise be unbounded
/// re-entrant recursion (a <see cref="StackOverflowException"/> that terminates the process) into
/// this catchable error. The backstop only sees a single synchronous propagation on one thread; a
/// cycle driven concurrently from several threads is caught by the wiring-time check but not by the
/// backstop.
/// </remarks>
public class CyclicSeriesDependencyException : InvalidOperationException
{
	/// <summary>
	/// Initializes a new instance of the <see cref="CyclicSeriesDependencyException"/> class.
	/// </summary>
	/// <param name="cycle">The series forming the cycle, in dependency order.</param>
	public CyclicSeriesDependencyException(IReadOnlyList<TimeSeries> cycle)
		: base(BuildMessage(cycle))
	{
		Cycle = cycle;
	}

	/// <summary>
	/// The series that are forming the detected cycle, in dependency order. The first and last
	/// entries are the same series (the one that would depend on itself).
	/// </summary>
	public IReadOnlyList<TimeSeries> Cycle { get; }

	private static string BuildMessage(IReadOnlyList<TimeSeries> cycle)
	{
		string path = string.Join(" -> ", cycle.Select(Describe));
		return "A cyclic dependency between time series was detected: " + path +
			". A series must not feed back into itself, directly or transitively.";
	}

	private static string Describe(TimeSeries series)
	{
		if (!string.IsNullOrEmpty(series.FileNamePrefix))
			return series.FileNamePrefix;
		if (!string.IsNullOrEmpty(series.Directory))
			return series.Directory;
		return series.GetType().Name;
	}
}
