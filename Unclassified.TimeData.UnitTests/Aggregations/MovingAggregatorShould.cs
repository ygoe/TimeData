using Unclassified.TimeData.Aggregations;

namespace Unclassified.TimeData.UnitTests.Aggregations;

/// <summary>
/// Tests for behavior shared by all moving aggregators, exercised through one representative
/// subclass (<see cref="MovingSumAggregator"/>), like <see cref="AggregatorFinishIntervalShould"/>
/// uses <see cref="AverageAggregator"/> for the interval base.
/// </summary>
[TestClass]
public class MovingAggregatorShould
{
	private static readonly Duration oneMinute = Duration.Parse("PT1M");
	private static readonly Duration twoMinutes = Duration.Parse("PT2M");
	private static readonly Duration threeMinutes = Duration.Parse("PT3M");
	private static readonly Duration fiveMinutes = Duration.Parse("PT5M");

	/// <summary>
	/// Checks that a tick writes one result over the preceding window, stamped at the window end.
	/// </summary>
	[TestMethod]
	public void EndStampResultAtWindowEnd()
	{
		using var f = new MovingFixture(oneMinute, threeMinutes);
		f.Add(0, 5);
		f.Add(1, 10);
		f.Add(2, 20);
		using var agg = new MovingSumAggregator(f.Source, f.Dest, threeMinutes);
		agg.Initialize();

		agg.Tick(f.At(3));

		// The single tick writes exactly one record, stamped at the window end (slot 3)
		TestHelper.AssertRecord(new TimeValue(f.At(3), 35, TimeValueFlags.Unrated), f.DestAt(3));
		Assert.IsTrue(f.DestAt(2).IsEmpty);
	}

	/// <summary>
	/// Checks that the next tick moves the window by one slot, so the oldest slot drops out of the
	/// result.
	/// </summary>
	[TestMethod]
	public void SlideWindowAndDropOldestSlot()
	{
		using var f = new MovingFixture(oneMinute, threeMinutes);
		f.Add(0, 5);
		f.Add(1, 10);
		f.Add(2, 20);
		f.Add(3, 40);
		using var agg = new MovingSumAggregator(f.Source, f.Dest, threeMinutes);
		agg.Initialize();

		agg.Tick(f.At(3));
		agg.Tick(f.At(4));

		// At slot 3: slots 0,1,2 -> 35; at slot 4: slots 1,2,3 -> 70 (slot 0 dropped out)
		TestHelper.AssertRecordNoTime(new TimeValue(35, TimeValueFlags.Unrated), f.DestAt(3));
		TestHelper.AssertRecordNoTime(new TimeValue(70, TimeValueFlags.Unrated), f.DestAt(4));
	}

	/// <summary>
	/// Checks that a result is marked Provisional while the source data does not cover the whole
	/// window yet.
	/// </summary>
	[TestMethod]
	public void MarkProvisionalUntilWindowFull()
	{
		using var f = new MovingFixture(oneMinute, fiveMinutes);
		// Data only starts at slot 3, so the 5-minute window back to slot 0 is not yet covered
		f.Add(3, 10);
		f.Add(4, 20);
		using var agg = new MovingSumAggregator(f.Source, f.Dest, fiveMinutes);
		agg.Initialize();

		agg.Tick(f.At(5));

		TestHelper.AssertRecordNoTime(new TimeValue(30, TimeValueFlags.Provisional), f.DestAt(5));
	}

	/// <summary>
	/// Checks that a result over a window fully covered by source data is not marked Provisional.
	/// </summary>
	[TestMethod]
	public void NotMarkProvisionalWhenWindowFull()
	{
		using var f = new MovingFixture(oneMinute, threeMinutes);
		f.Add(0, 5);
		f.Add(1, 10);
		f.Add(2, 20);
		using var agg = new MovingSumAggregator(f.Source, f.Dest, threeMinutes);
		agg.Initialize();

		agg.Tick(f.At(3));

		TestHelper.AssertRecordNoTime(new TimeValue(35, TimeValueFlags.Unrated), f.DestAt(3));
	}

	/// <summary>
	/// Checks that Recalculate rewrites the results from the given time and clears stale records
	/// past the last source slot.
	/// </summary>
	[TestMethod]
	public void RegenerateRangeOnRecalculate()
	{
		using var f = new MovingFixture(oneMinute, twoMinutes);
		f.Add(0, 1);
		f.Add(1, 2);
		f.Add(2, 3);
		f.Add(3, 4);
		f.Add(4, 5);
		using var agg = new MovingSumAggregator(f.Source, f.Dest, twoMinutes);
		agg.Initialize();

		// Plant stale records a recalculation must repair: one inside the regenerated range, and
		// one past the last source slot that must be cleared rather than left behind
		f.Dest.AddOrUpdate(new TimeValue(f.At(2), 999));
		f.Dest.AddOrUpdate(new TimeValue(f.At(5), 999));

		agg.Recalculate(f.At(0));

		// 2-minute window (2 slots): slot 2 -> slots 0,1 = 3 (overwriting the stale 999);
		// slot 3 -> 1,2 = 5; slot 4 -> 2,3 = 7
		TestHelper.AssertRecordNoTime(new TimeValue(3, TimeValueFlags.Unrated), f.DestAt(2));
		TestHelper.AssertRecordNoTime(new TimeValue(5, TimeValueFlags.Unrated), f.DestAt(3));
		TestHelper.AssertRecordNoTime(new TimeValue(7, TimeValueFlags.Unrated), f.DestAt(4));
		// The stale record past the source's last slot was cleared, not left stale
		Assert.IsTrue(f.DestAt(5).IsEmpty);
	}

	/// <summary>
	/// Checks that a tick after several elapsed slots writes a result for each of them.
	/// </summary>
	[TestMethod]
	public void FillElapsedSlotsOnTick()
	{
		using var f = new MovingFixture(oneMinute, twoMinutes);
		f.Add(0, 1);
		f.Add(1, 2);
		f.Add(2, 3);
		f.Add(3, 4);
		f.Add(4, 5);
		using var agg = new MovingSumAggregator(f.Source, f.Dest, twoMinutes);
		agg.Initialize();
		agg.Tick(f.At(2));

		agg.Tick(f.At(5));

		// 2-minute window (2 slots): slot 3 -> 1,2 = 5; slot 4 -> 2,3 = 7; slot 5 -> 3,4 = 9
		TestHelper.AssertRecordNoTime(new TimeValue(5, TimeValueFlags.Unrated), f.DestAt(3));
		TestHelper.AssertRecordNoTime(new TimeValue(7, TimeValueFlags.Unrated), f.DestAt(4));
		TestHelper.AssertRecordNoTime(new TimeValue(9, TimeValueFlags.Unrated), f.DestAt(5));
	}
}
