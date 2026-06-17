using Unclassified.TimeData.Aggregations;
using Unclassified.TimeData.UnitTests.Helpers;
using static Unclassified.TimeData.UnitTests.Helpers.TestHelper;

namespace Unclassified.TimeData.UnitTests.Aggregations;

[TestClass]
public class MovingAverageAggregatorShould
{
	private static readonly Duration OneMinute = Duration.Parse("PT1M");
	private static readonly Duration ThreeMinutes = Duration.Parse("PT3M");

	[TestMethod]
	public void AverageValuesOverWindow()
	{
		using var f = new MovingFixture(OneMinute, ThreeMinutes);
		f.Add(0, 10);
		f.Add(1, 20);
		f.Add(2, 30);
		using var agg = new MovingAverageAggregator(f.Source, f.Dest, ThreeMinutes);
		agg.Initialize();

		agg.Tick(f.At(3));

		AssertRecordNoTime(new TimeValue(20d, TimeValueFlags.Unrated), f.DestAt(3));
	}

	[TestMethod]
	public void CarryDistinctMinMaxRange()
	{
		using var f = new MovingFixture(OneMinute, ThreeMinutes, hasMinMax: true);
		f.AddMinMax(0, 20, 10, 30);
		f.AddMinMax(1, 40, 30, 50);
		f.AddMinMax(2, 30, 20, 40);
		using var agg = new MovingAverageAggregator(f.Source, f.Dest, ThreeMinutes);
		agg.Initialize();

		agg.Tick(f.At(3));

		// Mean of the values, with the widest min and max across the window's slots
		AssertRecordWithMinMaxNoTime(new TimeValue(30d, 10, 50, TimeValueFlags.Unrated), f.DestAt(3));
	}

	[TestMethod]
	public void ExcludeProvisionalCurrentSlot()
	{
		using var f = new MovingFixture(OneMinute, ThreeMinutes);
		f.Add(0, 10);
		f.Add(1, 20);
		f.Add(2, 30);
		// The still-open slot at the window end must not distort the mean
		f.Add(3, 1000);
		using var agg = new MovingAverageAggregator(f.Source, f.Dest, ThreeMinutes);
		agg.Initialize();

		agg.Tick(f.At(3));

		AssertRecordNoTime(new TimeValue(20d, TimeValueFlags.Unrated), f.DestAt(3));
	}
}
