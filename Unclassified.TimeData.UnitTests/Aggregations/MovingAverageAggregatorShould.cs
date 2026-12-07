using Unclassified.TimeData.Aggregations;
using static Unclassified.TimeData.UnitTests.TestSupport.TestHelper;

namespace Unclassified.TimeData.UnitTests.Aggregations;

/// <summary>
/// Tests for behavior specific to <see cref="MovingAverageAggregator"/>.
/// </summary>
[TestClass]
public class MovingAverageAggregatorShould
{
	private static readonly Duration oneMinute = Duration.Parse("PT1M");
	private static readonly Duration threeMinutes = Duration.Parse("PT3M");

	/// <summary>
	/// Checks that a tick writes the mean of the source values in the window.
	/// </summary>
	[TestMethod]
	public void AverageValuesOverWindow()
	{
		using var f = new MovingFixture(oneMinute, threeMinutes);
		f.Add(0, 10);
		f.Add(1, 20);
		f.Add(2, 30);
		using var agg = new MovingAverageAggregator(f.Source, f.Dest, threeMinutes);
		agg.Initialize();

		agg.Tick(f.At(3));

		AssertRecordNoTime(new TimeValue(20, TimeValueFlags.Unrated), f.DestAt(3));
	}

	/// <summary>
	/// Checks that the result carries the lowest minimum and highest maximum of the window's slots
	/// alongside the mean.
	/// </summary>
	[TestMethod]
	public void CarryDistinctMinMaxRange()
	{
		using var f = new MovingFixture(oneMinute, threeMinutes, hasMinMax: true);
		f.AddMinMax(0, 20, 10, 30);
		f.AddMinMax(1, 40, 30, 50);
		f.AddMinMax(2, 30, 20, 40);
		using var agg = new MovingAverageAggregator(f.Source, f.Dest, threeMinutes);
		agg.Initialize();

		agg.Tick(f.At(3));

		// Mean of the values, with the widest min and max across the window's slots
		AssertRecordWithMinMaxNoTime(new TimeValue(30, 10, 50, TimeValueFlags.Unrated), f.DestAt(3));
	}

	/// <summary>
	/// Checks that the still-open slot at the window end is left out of the mean.
	/// </summary>
	[TestMethod]
	public void ExcludeProvisionalCurrentSlot()
	{
		using var f = new MovingFixture(oneMinute, threeMinutes);
		f.Add(0, 10);
		f.Add(1, 20);
		f.Add(2, 30);
		// The still-open slot at the window end must not distort the mean
		f.Add(3, 1000);
		using var agg = new MovingAverageAggregator(f.Source, f.Dest, threeMinutes);
		agg.Initialize();

		agg.Tick(f.At(3));

		AssertRecordNoTime(new TimeValue(20, TimeValueFlags.Unrated), f.DestAt(3));
	}

	/// <summary>
	/// Checks that a missing slot in the window is left out of the mean and marks the result
	/// Incomplete.
	/// </summary>
	[TestMethod]
	public void MarkResultIncompleteWithMissingSlot()
	{
		using var f = new MovingFixture(oneMinute, threeMinutes);
		f.Add(0, 10);
		f.Add(1, 0, TimeValueFlags.Missing);
		f.Add(2, 30);
		using var agg = new MovingAverageAggregator(f.Source, f.Dest, threeMinutes);
		agg.Initialize();

		agg.Tick(f.At(3));

		AssertRecordNoTime(new TimeValue(20, TimeValueFlags.Incomplete), f.DestAt(3));
	}
}
