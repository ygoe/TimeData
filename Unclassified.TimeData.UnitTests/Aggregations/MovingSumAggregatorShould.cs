using Unclassified.TimeData.Aggregations;
using Unclassified.TimeData.UnitTests.Helpers;
using static Unclassified.TimeData.UnitTests.Helpers.TestHelper;

namespace Unclassified.TimeData.UnitTests.Aggregations;

[TestClass]
public class MovingSumAggregatorShould
{
	private static readonly Duration OneMinute = Duration.Parse("PT1M");
	private static readonly Duration ThreeMinutes = Duration.Parse("PT3M");

	[TestMethod]
	public void SumValuesOverWindow()
	{
		using var f = new MovingFixture(OneMinute, ThreeMinutes);
		f.Add(0, 5);
		f.Add(1, 10);
		f.Add(2, 20);
		using var agg = new MovingSumAggregator(f.Source, f.Dest, ThreeMinutes);
		agg.Initialize();

		agg.Tick(f.At(3));

		AssertRecordNoTime(new TimeValue(35d, TimeValueFlags.Unrated), f.DestAt(3));
	}

	[TestMethod]
	public void SumCountSourceForMovingCount()
	{
		// Pointed at a CountAggregator's per-interval counts, the same sum reduction yields a moving count
		using var f = new MovingFixture(OneMinute, ThreeMinutes);
		f.Add(0, 3);
		f.Add(1, 1);
		f.Add(2, 4);
		using var agg = new MovingSumAggregator(f.Source, f.Dest, ThreeMinutes);
		agg.Initialize();

		agg.Tick(f.At(3));

		AssertRecordNoTime(new TimeValue(8d, TimeValueFlags.Unrated), f.DestAt(3));
	}

	[TestMethod]
	public void TreatMissingSlotAsZero()
	{
		using var f = new MovingFixture(OneMinute, ThreeMinutes);
		f.Add(0, 5);
		// slot 1 has no record (a quiet interval): it contributes zero and does not mark Incomplete
		f.Add(2, 20);
		using var agg = new MovingSumAggregator(f.Source, f.Dest, ThreeMinutes);
		agg.Initialize();

		agg.Tick(f.At(3));

		AssertRecordNoTime(new TimeValue(25d, TimeValueFlags.Unrated), f.DestAt(3));
	}

	[TestMethod]
	public void IgnoreSourceRatings()
	{
		using var f = new MovingFixture(OneMinute, ThreeMinutes);
		f.Add(0, 1, TimeValueFlags.Good);
		f.Add(1, 2, TimeValueFlags.Warning);
		f.Add(2, 3, TimeValueFlags.Error);
		using var agg = new MovingSumAggregator(f.Source, f.Dest, ThreeMinutes);
		agg.Initialize();

		agg.Tick(f.At(3));

		// Sum ignores ratings, so the Error rating is not propagated to the result
		AssertRecordNoTime(new TimeValue(6d, TimeValueFlags.Unrated), f.DestAt(3));
	}
}
