namespace Unclassified.TimeData.Aggregations;

/// <summary>
/// Selects the source resolution for each level of a downsampling chain, so that each level reads
/// the next finer level instead of the raw data.
/// </summary>
/// <remarks>
/// <para>
/// Add the intervals of all resolution levels of one metric, e.g. 15 seconds, 1 minute, 5 minutes,
/// 1 hour and 1 day, and then ask for the source of each level: the 1-hour level reads from the
/// 5-minute level, which reads from the 1-minute level, and so on. Each level is cheap to keep up
/// to date, and adding a level only needs the next finer one to exist. The finest level gets no
/// source from the selector; it aggregates the raw series.
/// </para>
/// <para>
/// Use this only for downsampling, where every level means the same quantity, i.e. the same
/// <see cref="AverageAggregator"/>, <see cref="FirstAggregator"/> or <see cref="LastAggregator"/>
/// function on all levels. A statistic such as a sum or a difference must be computed from the raw
/// series, because applying it to an already aggregated series distorts it.
/// </para>
/// </remarks>
public class DownsamplingSourceSelector
{
	private readonly List<Duration> durations = [];

	/// <summary>
	/// Adds the interval of a resolution level that can serve as a source.
	/// </summary>
	/// <param name="duration">The interval of the level's series.</param>
	public void AddSource(Duration duration)
	{
		durations.Add(duration);
	}

	/// <summary>
	/// Adds the intervals of several resolution levels that can serve as sources.
	/// </summary>
	/// <param name="durations">The intervals of the levels' series.</param>
	public void AddSources(IEnumerable<Duration> durations)
	{
		this.durations.AddRange(durations);
	}

	/// <summary>
	/// Finds the longest of the added durations that is shorter than
	/// <paramref name="destinationDuration"/> and divides it evenly.
	/// </summary>
	/// <param name="destinationDuration">The duration of the destination series.</param>
	/// <returns>The duration of the best source to use for downsampling to the destination series,
	///   or <see cref="Duration.Zero"/> if no added duration fits, so that the raw series is the
	///   source.</returns>
	/// <remarks>
	/// The destination's own duration may be among the added ones; it is skipped.
	/// </remarks>
	public Duration FindBestSourceFor(Duration destinationDuration)
	{
		var otherDurations = durations.Where(d => d != destinationDuration);
		var orderedDurations = otherDurations.OrderByDescending(d => d, SimpleDurationComparer.Default);
		return orderedDurations.FirstOrDefault(destinationDuration.IsDivisableBy);
	}
}
