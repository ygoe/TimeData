namespace Unclassified.TimeData;

/// <summary>
/// An approximate duration comparer that considers a month to have 30 days.
/// </summary>
/// <remarks>
/// <see cref="Duration"/> itself has no ordering because a month has no fixed length. This
/// comparer gives one that is good enough to sort durations like <c>PT1H</c>, <c>P1D</c> and
/// <c>P1M</c>, e.g. for <c>OrderBy</c>.
/// </remarks>
public class SimpleDurationComparer : IComparer<Duration>
{
	/// <summary>
	/// The shared instance of the comparer.
	/// </summary>
	public static readonly SimpleDurationComparer Default = new();

	/// <inheritdoc/>
	public int Compare(Duration a, Duration b) => Comparison(a, b);

	/// <summary>
	/// Compares two durations approximately, considering a month to have 30 days. It fits a
	/// <see cref="Comparison{T}"/> delegate, e.g. for <see cref="List{T}.Sort(Comparison{T})"/>.
	/// </summary>
	/// <param name="a">The first duration.</param>
	/// <param name="b">The second duration.</param>
	/// <returns>A negative number if <paramref name="a"/> is shorter than
	///   <paramref name="b"/>, 0 if both are about equally long, or a positive number if
	///   <paramref name="a"/> is longer.</returns>
	public static int Comparison(Duration a, Duration b)
	{
		long aTicks = a.Months * 30 * TimeSpan.TicksPerDay + a.Ticks;
		long bTicks = b.Months * 30 * TimeSpan.TicksPerDay + b.Ticks;
		return aTicks.CompareTo(bTicks);
	}
}
