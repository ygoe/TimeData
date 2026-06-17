using Unclassified.TimeData.Aggregations;
using Unclassified.TimeData.UnitTests.Helpers;
using static Unclassified.TimeData.UnitTests.Helpers.TestHelper;

namespace Unclassified.TimeData.UnitTests.Aggregations;

[TestClass]
public class MovingMaximumAggregatorShould
{
	private static readonly Duration OneMinute = Duration.Parse("PT1M");
	private static readonly Duration TwoMinutes = Duration.Parse("PT2M");
	private static readonly Duration ThreeMinutes = Duration.Parse("PT3M");

	[TestMethod]
	public void TakeMaximumOverWindow()
	{
		using var f = new MovingFixture(OneMinute, ThreeMinutes);
		f.Add(0, 30);
		f.Add(1, 10);
		f.Add(2, 20);
		using var agg = new MovingMaximumAggregator(f.Source, f.Dest, ThreeMinutes);
		agg.Initialize();

		agg.Tick(f.At(3));

		AssertRecordNoTime(new TimeValue(30d, TimeValueFlags.Unrated), f.DestAt(3));
	}

	[TestMethod]
	public void IncludeProvisionalCurrentSlot()
	{
		using var f = new MovingFixture(OneMinute, ThreeMinutes);
		f.Add(0, 10);
		f.Add(1, 20);
		f.Add(2, 15);
		// The still-open slot at the window end is included, so a fresh high shows immediately
		f.Add(3, 50);
		using var agg = new MovingMaximumAggregator(f.Source, f.Dest, ThreeMinutes);
		agg.Initialize();

		agg.Tick(f.At(3));

		AssertRecordNoTime(new TimeValue(50d, TimeValueFlags.Unrated), f.DestAt(3));
	}

	[TestMethod]
	public void UseSourceMaximumWhenAvailable()
	{
		using var f = new MovingFixture(OneMinute, TwoMinutes, hasMinMax: true);
		f.AddMinMax(0, 50, 40, 60);
		f.AddMinMax(1, 55, 45, 65);
		using var agg = new MovingMaximumAggregator(f.Source, f.Dest, TwoMinutes);
		agg.Initialize();

		agg.Tick(f.At(2));

		// The maximum is taken from the slots' own maximums, not their values
		AssertRecordNoTime(new TimeValue(65d, TimeValueFlags.Unrated), f.DestAt(2));
	}
}
