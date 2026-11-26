namespace Unclassified.TimeData;

/// <summary>
/// An approximate duration comparer that considers a month to have 30 days.
/// </summary>
public class SimpleDurationComparer : IComparer<Duration>
{
	public static readonly SimpleDurationComparer Default = new();

	/// <inheritdoc/>
	public int Compare(Duration a, Duration b) => Comparison(a, b);

	public static int Comparison(Duration a, Duration b)
	{
		long aTicks = a.Months * 30 * TimeSpan.TicksPerDay + a.Ticks;
		long bTicks = b.Months * 30 * TimeSpan.TicksPerDay + b.Ticks;
		return aTicks.CompareTo(bTicks);
	}
}
