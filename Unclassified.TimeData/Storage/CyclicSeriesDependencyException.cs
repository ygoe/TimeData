namespace Unclassified.TimeData.Storage;

/// <summary>
/// The exception that is thrown when adding a record re-enters a time series that is still
/// propagating an earlier record on the same call chain, i.e. the series feeds back into itself
/// through its <see cref="TimeSeries.RecordAdded"/> subscribers.
/// </summary>
/// <remarks>
/// Such a back-edge is an unsupported wiring mistake (see the thread-safety notes for
/// <see cref="TimeSeries"/>). Detecting it turns what would otherwise be unbounded re-entrant
/// recursion (a <see cref="StackOverflowException"/> that terminates the process) into a catchable
/// error that names the series on the cycle. Only cycles within a single synchronous propagation on
/// one thread are detected; a cycle driven concurrently from several threads is not (it can still
/// deadlock).
/// </remarks>
public class CyclicSeriesDependencyException : InvalidOperationException
{
	/// <summary>
	/// Initializes a new instance of the <see cref="CyclicSeriesDependencyException"/> class.
	/// </summary>
	/// <param name="cycle">The series forming the cycle, in propagation order.</param>
	public CyclicSeriesDependencyException(IReadOnlyList<TimeSeries> cycle)
		: base(BuildMessage(cycle))
	{
		Cycle = cycle;
	}

	/// <summary>
	/// The series that are forming the detected cycle, in propagation order. The first and last
	/// entries are the same series (the one that was re-entered).
	/// </summary>
	public IReadOnlyList<TimeSeries> Cycle { get; }

	private static string BuildMessage(IReadOnlyList<TimeSeries> cycle)
	{
		string path = string.Join(" -> ", cycle.Select(Describe));
		return "A cyclic dependency between time series was detected while propagating a record: " +
			path + ". A series must not feed back into itself through its RecordAdded subscribers.";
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
