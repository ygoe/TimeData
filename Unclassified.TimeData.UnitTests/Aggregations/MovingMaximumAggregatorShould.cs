using Unclassified.TimeData.Aggregations;
using static Unclassified.TimeData.UnitTests.TestSupport.TestHelper;

namespace Unclassified.TimeData.UnitTests.Aggregations;

/// <summary>
/// Tests for behavior specific to <see cref="MovingMaximumAggregator"/>.
/// </summary>
[TestClass]
public class MovingMaximumAggregatorShould
{
	private static readonly Duration oneMinute = Duration.Parse("PT1M");
	private static readonly Duration twoMinutes = Duration.Parse("PT2M");
	private static readonly Duration threeMinutes = Duration.Parse("PT3M");

	/// <summary>
	/// Checks that a tick writes the highest source value in the window.
	/// </summary>
	[TestMethod]
	public void TakeMaximumOverWindow()
	{
		using var f = new MovingFixture(oneMinute, threeMinutes);
		f.Add(0, 30);
		f.Add(1, 10);
		f.Add(2, 20);
		using var agg = new MovingMaximumAggregator(f.Source, f.Dest, threeMinutes);
		agg.Initialize();

		agg.Tick(f.At(3));

		AssertRecordNoTime(new TimeValue(30, TimeValueFlags.Unrated), f.DestAt(3));
	}

	/// <summary>
	/// Checks that the still-open slot at the window end is included in the maximum.
	/// </summary>
	[TestMethod]
	public void IncludeProvisionalCurrentSlot()
	{
		using var f = new MovingFixture(oneMinute, threeMinutes);
		f.Add(0, 10);
		f.Add(1, 20);
		f.Add(2, 15);
		// The still-open slot at the window end is included, so a fresh high shows immediately
		f.Add(3, 50);
		using var agg = new MovingMaximumAggregator(f.Source, f.Dest, threeMinutes);
		agg.Initialize();

		agg.Tick(f.At(3));

		AssertRecordNoTime(new TimeValue(50, TimeValueFlags.Unrated), f.DestAt(3));
	}

	/// <summary>
	/// Checks that a source with min/max values contributes its slots' maximums instead of their
	/// values.
	/// </summary>
	[TestMethod]
	public void UseSourceMaximumWhenAvailable()
	{
		using var f = new MovingFixture(oneMinute, twoMinutes, hasMinMax: true);
		f.AddMinMax(0, 50, 40, 60);
		f.AddMinMax(1, 55, 45, 65);
		using var agg = new MovingMaximumAggregator(f.Source, f.Dest, twoMinutes);
		agg.Initialize();

		agg.Tick(f.At(2));

		// The maximum is taken from the slots' own maximums, not their values
		AssertRecordNoTime(new TimeValue(65, TimeValueFlags.Unrated), f.DestAt(2));
	}

	/// <summary>
	/// Checks that a source record added between ticks updates the result without waiting for the
	/// next tick.
	/// </summary>
	[TestMethod]
	public void UpdateResultForLiveRecordBetweenTicks()
	{
		using var f = new MovingFixture(oneMinute, threeMinutes);
		f.Add(0, 10);
		f.Add(1, 20);
		f.Add(2, 15);
		using var agg = new MovingMaximumAggregator(f.Source, f.Dest, threeMinutes);
		agg.Initialize();
		agg.Tick(f.At(2));

		f.Add(3, 50);

		AssertRecordNoTime(new TimeValue(50, TimeValueFlags.Unrated), f.DestAt(3));
	}

	/// <summary>
	/// Checks that a missing slot in the window is left out of the maximum and marks the result
	/// Incomplete.
	/// </summary>
	[TestMethod]
	public void MarkResultIncompleteWithMissingSlot()
	{
		using var f = new MovingFixture(oneMinute, threeMinutes);
		f.Add(0, 10);
		f.Add(1, 0, TimeValueFlags.Missing);
		f.Add(2, 30);
		using var agg = new MovingMaximumAggregator(f.Source, f.Dest, threeMinutes);
		agg.Initialize();

		agg.Tick(f.At(3));

		AssertRecordNoTime(new TimeValue(30, TimeValueFlags.Incomplete), f.DestAt(3));
	}
}
