namespace Unclassified.TimeData.UnitTests.TestSupport;

/// <summary>
/// A clock that stands still at the UTC time that it is created with.
/// </summary>
internal sealed class FixedTimeProvider(DateTime utcNow) : TimeProvider
{
	public override DateTimeOffset GetUtcNow() => new(utcNow);
}
