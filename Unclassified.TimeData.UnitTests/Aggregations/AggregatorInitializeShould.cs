using Unclassified.TimeData.Aggregations;
using Unclassified.TimeData.UnitTests.Helpers;
using static Unclassified.TimeData.UnitTests.Helpers.TestHelper;

namespace Unclassified.TimeData.UnitTests.Aggregations;

/// <summary>
/// Tests for the non-virtual <see cref="Aggregator.Initialize"/> method on the abstract
/// <see cref="Aggregator"/> base class, focusing on the branches that the per-aggregator tests
/// never reach because they always initialize against an empty destination: the
/// resume-from-partial-interval restart path (destination already populated) and the
/// empty-destination catch-up replay. A single concrete implementation is enough to exercise it;
/// <see cref="AverageAggregator"/> is used because it is the most common downsampling case and the
/// only one that emits distinct min/max values, which makes the assertions richer.
/// </summary>
[TestClass]
public class AggregatorInitializeShould
{
	[TestMethod]
	public void ResumePartialIntervalSeamlesslyAfterRestart()
	{
		// A restart in the middle of an open interval must not lose the records already aggregated
		// into it. After the restart, Initialize re-seeds the interval state from the last source
		// record, so the next record continues the still-open 6:00 interval exactly as if the
		// aggregator had never stopped.
		var expected = BuildContinuous("6:15", "6:30", "6:45");

		using var f = new SeriesFixture();
		using (var aggregator1 = new AverageAggregator(f.Source, f.Dest))
		{
			aggregator1.Initialize();
			f.AddSourceRecord("6:15", 10);
			f.AddSourceRecord("6:30", 20);
		}
		// Dispose simulates an application shutdown; the series keep their data.

		// Restart: a fresh aggregator initializes against the now non-empty destination.
		using var aggregator2 = new AverageAggregator(f.Source, f.Dest);
		aggregator2.Initialize();

		// A new live record arrives in the same, still-open interval.
		f.AddSourceRecord("6:45", 30);

		AssertRecordsWithMinMax(expected, [.. f.Dest.GetRange(f.Anchor, DateTime.MaxValue)]);
	}

	[TestMethod]
	public void FinishCarriedIntervalAfterRestartWhenNextRecordIsLater()
	{
		// Like the previous test, but the first record after the restart lands in a later interval.
		// The resumed state must correctly finalize the 6:00 interval and carry its last value
		// forward across the skipped 7:00 interval, matching an uninterrupted run.
		var expected = BuildContinuous("6:15", "6:30", "8:30");

		using var f = new SeriesFixture();
		using (var aggregator1 = new AverageAggregator(f.Source, f.Dest))
		{
			aggregator1.Initialize();
			f.AddSourceRecord("6:15", 10);
			f.AddSourceRecord("6:30", 20);
		}

		using var aggregator2 = new AverageAggregator(f.Source, f.Dest);
		aggregator2.Initialize();

		f.AddSourceRecord("8:30", 30);

		AssertRecordsWithMinMax(expected, [.. f.Dest.GetRange(f.Anchor, DateTime.MaxValue)]);
	}

	[TestMethod]
	public void LoadExistingSourceDataWhenDestinationIsEmpty()
	{
		// Creating an aggregation after source data already exists must back-fill the destination
		// from the source on Initialize (the empty-destination catch-up branch). The result must
		// match feeding the same records live one by one.
		var expected = BuildContinuous("6:15", "7:15", "8:15");

		using var f = new SeriesFixture();
		// Seed the source before any aggregator is attached, so the records are only picked up by
		// the Initialize-time replay, not by live RecordAdded events.
		f.AddSourceRecord("6:15", 10);
		f.AddSourceRecord("7:15", 20);
		f.AddSourceRecord("8:15", 30);

		using var aggregator = new AverageAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		AssertRecordsWithMinMax(expected, [.. f.Dest.GetRange(f.Anchor, DateTime.MaxValue)]);
	}

	[TestMethod]
	public void TrimDestinationRecordsBeyondLastSourceRecordOnResume()
	{
		// If source data was removed while the aggregator was down, the resume path must drop the
		// now-orphaned destination records beyond the new last source record, so the destination
		// does not keep stale intervals that no source data backs anymore. The remaining
		// destination must match what an uninterrupted run of just the surviving source records
		// would have produced (the previously finalized 7:00 interval legitimately re-opens as the
		// new current interval once the 8:15 record that had finalized it is gone).
		var expected = BuildContinuous("6:15", "7:15");

		using var f = new SeriesFixture();
		using (var aggregator1 = new AverageAggregator(f.Source, f.Dest))
		{
			aggregator1.Initialize();
			f.AddSourceRecord("6:15", 10);
			f.AddSourceRecord("7:15", 20);
			f.AddSourceRecord("8:15", 30);
		}

		// The last source record disappears while no aggregator is listening.
		f.Source.AddOrUpdate(TimeValue.EmptyFor(f.At("8:15")));

		using var aggregator2 = new AverageAggregator(f.Source, f.Dest);
		aggregator2.Initialize();

		// 8:00 had no source backing anymore and was trimmed.
		f.AssertDestEmptyAt("8:00");
		AssertRecordsWithMinMax(expected, [.. f.Dest.GetRange(f.Anchor, DateTime.MaxValue)]);
	}

	/// <summary>
	/// Builds the destination produced by aggregating the given source times (each with a distinct
	/// ascending value) live, without any restart, and returns the full destination range. Used as
	/// the reference a restart scenario must reproduce.
	/// </summary>
	private static List<TimeValue> BuildContinuous(params string[] addTimes)
	{
		using var reference = new SeriesFixture();
		using var aggregator = new AverageAggregator(reference.Source, reference.Dest);
		aggregator.Initialize();
		double value = 10;
		foreach (string addTime in addTimes)
		{
			reference.AddSourceRecord(addTime, value);
			value += 10;
		}
		return [.. reference.Dest.GetRange(reference.Anchor, DateTime.MaxValue)];
	}
}
