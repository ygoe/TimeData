using Unclassified.TimeData.Aggregations;
using Unclassified.TimeData.UnitTests.Helpers;
using static Unclassified.TimeData.UnitTests.Helpers.TestHelper;

namespace Unclassified.TimeData.UnitTests.Aggregations;

[TestClass]
public class MovingMinimumAggregatorShould
{
	private static readonly Duration OneMinute = Duration.Parse("PT1M");
	private static readonly Duration TwoMinutes = Duration.Parse("PT2M");
	private static readonly Duration ThreeMinutes = Duration.Parse("PT3M");

	[TestMethod]
	public void TakeMinimumOverWindow()
	{
		using var f = new MovingFixture(OneMinute, ThreeMinutes);
		f.Add(0, 30);
		f.Add(1, 10);
		f.Add(2, 20);
		using var agg = new MovingMinimumAggregator(f.Source, f.Dest, ThreeMinutes);
		agg.Initialize();

		agg.Tick(f.At(3));

		AssertRecordNoTime(new TimeValue(10d, TimeValueFlags.Unrated), f.DestAt(3));
	}

	[TestMethod]
	public void IncludeProvisionalCurrentSlot()
	{
		using var f = new MovingFixture(OneMinute, ThreeMinutes);
		f.Add(0, 50);
		f.Add(1, 60);
		f.Add(2, 55);
		// The still-open slot at the window end is included, so a fresh low shows immediately
		f.Add(3, 10);
		using var agg = new MovingMinimumAggregator(f.Source, f.Dest, ThreeMinutes);
		agg.Initialize();

		agg.Tick(f.At(3));

		AssertRecordNoTime(new TimeValue(10d, TimeValueFlags.Unrated), f.DestAt(3));
	}

	[TestMethod]
	public void UseSourceMinimumWhenAvailable()
	{
		using var f = new MovingFixture(OneMinute, TwoMinutes, hasMinMax: true);
		f.AddMinMax(0, 50, 40, 60);
		f.AddMinMax(1, 55, 45, 65);
		using var agg = new MovingMinimumAggregator(f.Source, f.Dest, TwoMinutes);
		agg.Initialize();

		agg.Tick(f.At(2));

		// The minimum is taken from the slots' own minimums, not their values
		AssertRecordNoTime(new TimeValue(40d, TimeValueFlags.Unrated), f.DestAt(2));
	}
}
