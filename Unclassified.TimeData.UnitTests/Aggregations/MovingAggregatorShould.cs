using Unclassified.TimeData.Aggregations;
using Unclassified.TimeData.UnitTests.Helpers;

namespace Unclassified.TimeData.UnitTests.Aggregations;

/// <summary>
/// Tests for behavior shared by all moving aggregators, exercised through one representative subclass
/// (<see cref="MovingSumAggregator"/>), like <see cref="AggregatorFinishIntervalShould"/> uses
/// <see cref="AverageAggregator"/> for the interval base.
/// </summary>
[TestClass]
public class MovingAggregatorShould
{
	private static readonly Duration OneMinute = Duration.Parse("PT1M");
	private static readonly Duration ThreeMinutes = Duration.Parse("PT3M");
	private static readonly Duration FiveMinutes = Duration.Parse("PT5M");

	[TestMethod]
	public void ThrowWhenWindowNotDivisibleByInterval()
	{
		using var f = new MovingFixture(Duration.Parse("PT2M"), FiveMinutes);
		Assert.ThrowsException<ArgumentException>(() =>
			new MovingSumAggregator(f.Source, f.Dest, FiveMinutes));
	}

	[TestMethod]
	public void EndStampResultAtWindowEnd()
	{
		using var f = new MovingFixture(OneMinute, ThreeMinutes);
		f.Add(0, 5);
		f.Add(1, 10);
		f.Add(2, 20);
		using var agg = new MovingSumAggregator(f.Source, f.Dest, ThreeMinutes);
		agg.Initialize();

		agg.Tick(f.At(3));

		// The single tick writes exactly one record, stamped at the window end (slot 3)
		TestHelper.AssertRecord(new TimeValue(f.At(3), 35, TimeValueFlags.Unrated), f.DestAt(3));
		Assert.IsTrue(f.DestAt(2).IsEmpty);
	}

	[TestMethod]
	public void SlideWindowAndDropOldestSlot()
	{
		using var f = new MovingFixture(OneMinute, ThreeMinutes);
		f.Add(0, 5);
		f.Add(1, 10);
		f.Add(2, 20);
		f.Add(3, 40);
		using var agg = new MovingSumAggregator(f.Source, f.Dest, ThreeMinutes);
		agg.Initialize();

		agg.Tick(f.At(3));
		agg.Tick(f.At(4));

		// At slot 3: slots 0,1,2 -> 35; at slot 4: slots 1,2,3 -> 70 (slot 0 dropped out)
		TestHelper.AssertRecordNoTime(new TimeValue(35d, TimeValueFlags.Unrated), f.DestAt(3));
		TestHelper.AssertRecordNoTime(new TimeValue(70d, TimeValueFlags.Unrated), f.DestAt(4));
	}

	[TestMethod]
	public void MarkProvisionalUntilWindowFull()
	{
		using var f = new MovingFixture(OneMinute, FiveMinutes);
		// Data only starts at slot 3, so the 5-minute window back to slot 0 is not yet covered
		f.Add(3, 10);
		f.Add(4, 20);
		using var agg = new MovingSumAggregator(f.Source, f.Dest, FiveMinutes);
		agg.Initialize();

		agg.Tick(f.At(5));

		TestHelper.AssertRecordNoTime(new TimeValue(30d, TimeValueFlags.Provisional), f.DestAt(5));
	}

	[TestMethod]
	public void NotMarkProvisionalWhenWindowFull()
	{
		using var f = new MovingFixture(OneMinute, ThreeMinutes);
		f.Add(0, 5);
		f.Add(1, 10);
		f.Add(2, 20);
		using var agg = new MovingSumAggregator(f.Source, f.Dest, ThreeMinutes);
		agg.Initialize();

		agg.Tick(f.At(3));

		TestHelper.AssertRecordNoTime(new TimeValue(35d, TimeValueFlags.Unrated), f.DestAt(3));
	}

	[TestMethod]
	public void RegenerateRangeOnRecalculate()
	{
		using var f = new MovingFixture(OneMinute, Duration.Parse("PT2M"));
		f.Add(0, 1);
		f.Add(1, 2);
		f.Add(2, 3);
		f.Add(3, 4);
		f.Add(4, 5);
		using var agg = new MovingSumAggregator(f.Source, f.Dest, Duration.Parse("PT2M"));
		agg.Initialize();

		agg.Recalculate(f.At(0));

		// 2-minute window (2 slots): slot 2 -> slots 0,1 = 3; slot 3 -> 1,2 = 5; slot 4 -> 2,3 = 7
		TestHelper.AssertRecordNoTime(new TimeValue(3d, TimeValueFlags.Unrated), f.DestAt(2));
		TestHelper.AssertRecordNoTime(new TimeValue(5d, TimeValueFlags.Unrated), f.DestAt(3));
		TestHelper.AssertRecordNoTime(new TimeValue(7d, TimeValueFlags.Unrated), f.DestAt(4));
	}
}
