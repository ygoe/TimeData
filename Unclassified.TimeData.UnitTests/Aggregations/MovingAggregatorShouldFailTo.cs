using Unclassified.TimeData.Aggregations;

namespace Unclassified.TimeData.UnitTests.Aggregations;

/// <summary>
/// Shows how all moving aggregators reject an invalid window, exercised through
/// <see cref="MovingSumAggregator"/>.
/// </summary>
[TestClass]
public class MovingAggregatorShouldFailTo
{
	[TestMethod]
	public void ConstructWithWindowNotDivisibleByInterval()
	{
		var fiveMinutes = Duration.Parse("PT5M");
		using var f = new MovingFixture(Duration.Parse("PT2M"), fiveMinutes);

		Assert.ThrowsExactly<ArgumentException>(() =>
			new MovingSumAggregator(f.Source, f.Dest, fiveMinutes));
	}
}
