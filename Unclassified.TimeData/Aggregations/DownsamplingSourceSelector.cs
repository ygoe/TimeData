namespace Unclassified.TimeData.Aggregations;

public class DownsamplingSourceSelector
{
	private readonly List<Duration> durations = [];

	public void AddSource(Duration duration)
	{
		durations.Add(duration);
	}

	public void AddSources(IEnumerable<Duration> durations)
	{
		this.durations.AddRange(durations);
	}

	/// <summary>
	/// Finds the longest of the added durations by that the <paramref name="destinationDuration"/>
	/// is divisable and that is not equal to the <paramref name="destinationDuration"/>, i.e. that
	/// is shorter than <paramref name="destinationDuration"/>.
	/// </summary>
	/// <param name="destinationDuration">The duration of the destination series.</param>
	/// <returns>The duration of the best source to use for downsampling to the destination series.</returns>
	public Duration FindBestSourceFor(Duration destinationDuration)
	{
		var otherDurations = durations.Where(d => d != destinationDuration);
		var orderedDurations = otherDurations.OrderByDescending(d => d, SimpleDurationComparer.Default);
		return orderedDurations.FirstOrDefault(destinationDuration.IsDivisableBy);
	}
}
