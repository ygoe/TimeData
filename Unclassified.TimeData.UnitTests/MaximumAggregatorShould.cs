using Unclassified.TimeData.Aggregations;
using Unclassified.TimeData.Storage;
using Unclassified.TimeData.UnitTests.Helpers;

namespace Unclassified.TimeData.UnitTests;

[TestClass]
public class MaximumAggregatorShould
{
	[TestMethod]
	public void AggregateMinMaxSourceUsingMaxValue()
	{
		// Regression test for a copy-paste bug in MaximumAggregator.Start(): when the source carries
		// distinct min/max ranges (HasMinMaxValues, e.g. a second-level aggregation over a min/max
		// destination series), folding a record into the running maximum must use its MaxValue, not
		// its MinValue. Using MinValue understated the maximum.
		//
		// Every record below has Value/MinValue/MaxValue deliberately spread apart so that the three
		// candidates would each produce a different result; the assertions pin the maximum to the
		// MaxValue.
		var sourceConfig = new TimeSeriesConfig
		{
			StorageType = TimeSeriesStorageType.Float64,
			Interval = Duration.Parse("PT1H"),
			Length = Duration.Parse("P1D"),
			HasMinMaxValues = true
		};
		using var f = new SeriesFixture(sourceConfig);

		using var aggregator = new MaximumAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		// First record ever: Add() routes straight to Start(), which folds this single record into
		// the running max. MaxValue (90) must win over Value (50) and MinValue (10).
		f.Source.AddOrUpdate(new TimeValue(f.At("6:30"), 50, 10, 90));
		Assert.AreEqual(f.At("6:00"), aggregator.IntervalStart);
		f.AssertDestAt("6:00", 90, TimeValueFlags.Incomplete);

		// New interval at 7:00. Start() seeds the running max from the previous interval's last
		// record carried forward (6:30, max 90), then folds in the in-interval record (7:30, max 60).
		// The carried-forward MaxValue 90 must dominate; the buggy MinValue path would have yielded
		// max(20, 20) = 20 here. Finishing the 6:00 interval also clears its Incomplete flag.
		f.Source.AddOrUpdate(new TimeValue(f.At("7:30"), 50, 20, 60));
		Assert.AreEqual(f.At("7:00"), aggregator.IntervalStart);
		f.AssertDestAt("6:00", 90);
		f.AssertDestAt("7:00", 90, TimeValueFlags.Incomplete);
	}
}
