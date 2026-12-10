using Unclassified.TimeData.Aggregations;
using Unclassified.TimeData.Storage;
using static Unclassified.TimeData.UnitTests.TestSupport.TestHelper;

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
	/// <summary>
	/// A restart in the middle of an open interval must not lose the records already aggregated into
	/// it: Initialize re-seeds the interval state from the last source record, so the next record
	/// continues the still-open interval exactly as if the aggregator had never stopped.
	/// </summary>
	[TestMethod]
	public void ResumePartialIntervalSeamlesslyAfterRestart()
	{
		var expected = BuildContinuous("6:15", "6:30", "6:45");

		using var f = new SeriesFixture(
			destConfig: SeriesFixture.DefaultHourlyDestConfigWithMinMax());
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

	/// <summary>
	/// Like <see cref="ResumePartialIntervalSeamlesslyAfterRestart"/>, but the first record after the
	/// restart lands in a later interval. The resumed state must finalize the open interval and carry
	/// its last value forward across the skipped interval, matching an uninterrupted run.
	/// </summary>
	[TestMethod]
	public void FinishCarriedIntervalAfterRestartWhenNextRecordIsLater()
	{
		var expected = BuildContinuous("6:15", "6:30", "8:30");

		using var f = new SeriesFixture(
			destConfig: SeriesFixture.DefaultHourlyDestConfigWithMinMax());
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

	/// <summary>
	/// Creating an aggregation after source data already exists must back-fill the destination from
	/// the source on Initialize (the empty-destination catch-up branch), producing the same result as
	/// feeding the records live one by one.
	/// </summary>
	[TestMethod]
	public void LoadExistingSourceDataWhenDestinationIsEmpty()
	{
		var expected = BuildContinuous("6:15", "7:15", "8:15");

		using var f = new SeriesFixture(
			destConfig: SeriesFixture.DefaultHourlyDestConfigWithMinMax());
		// Seed the source before any aggregator is attached, so the records are only picked up by
		// the Initialize-time replay, not by live RecordAdded events.
		f.AddSourceRecord("6:15", 10);
		f.AddSourceRecord("7:15", 20);
		f.AddSourceRecord("8:15", 30);

		using var aggregator = new AverageAggregator(f.Source, f.Dest) { TimeProvider = f.Clock };
		aggregator.Initialize();

		AssertRecordsWithMinMax(expected, [.. f.Dest.GetRange(f.Anchor, DateTime.MaxValue)]);
	}

	/// <summary>
	/// The back-fill counts the destination's length back from the aggregator's clock, so records
	/// that are long past on the system clock are replayed for a clock of that time.
	/// </summary>
	[TestMethod]
	public void LoadExistingSourceDataWithinLengthOfTimeProvider()
	{
		var anchor = TestAnchorDate.AddYears(-1);
		var clock = new FixedTimeProvider(anchor.AddHours(12));
		using var f = new SeriesFixture(anchor: anchor, clock: clock);
		f.AddSourceRecord("6:15", 10);

		using var aggregator = new AverageAggregator(f.Source, f.Dest) { TimeProvider = clock };
		aggregator.Initialize();

		Assert.AreEqual(10, f.Dest.Get(f.At("6:00")).Value);
	}

	/// <summary>
	/// A source record from before the destination's length, counted back from the aggregator's
	/// clock, is not replayed even though the source still has it.
	/// </summary>
	[TestMethod]
	public void SkipSourceDataBeforeLengthOfTimeProvider()
	{
		var clock = new FixedTimeProvider(TestAnchorDate.AddHours(30));
		using var f = new SeriesFixture(clock: clock);
		f.AddSourceRecord("5:15", 10);
		f.AddSourceRecord("6:00", 20);

		using var aggregator = new AverageAggregator(f.Source, f.Dest) { TimeProvider = clock };
		aggregator.Initialize();

		f.AssertDestEmptyAt("5:00");
		Assert.AreEqual(20, f.Dest.Get(f.At("6:00")).Value);
	}

	/// <summary>
	/// Completed fill records that FinishInterval wrote into the trailing intervals of an abandoned
	/// source must survive a restart: Initialize must not delete destination records beyond the last
	/// source record (only the still-open last interval is replayed), so FinishInterval can later
	/// resume from there instead of regenerating the whole gap.
	/// </summary>
	[TestMethod]
	public void PreserveCompletedFillRecordsBeyondLastSourceRecordOnResume()
	{
		using var f = new SeriesFixture(
			destConfig: SeriesFixture.DefaultHourlyDestConfigWithMinMax());
		using (var aggregator1 = new AverageAggregator(f.Source, f.Dest))
		{
			aggregator1.Initialize();
			f.AddSourceRecord("6:00", 10);
			aggregator1.FinishInterval(f.At("10:00"));
			// The gap is filled with the carried-forward value, completed (no Provisional flag).
			f.AssertDestAtWithMinMax("8:00", 10, 10, 10);
		}

		// Overwrite one fill record with a sentinel value the aggregation would never produce. If a
		// fresh Initialize preserves the fill, the sentinel survives unchanged; if it instead
		// trimmed the record, it would be empty, and if it regenerated it, it would be back to the
		// carried-forward 10. Asserting the sentinel therefore proves the record is kept as-is, not
		// recreated.
		f.Dest.AddOrUpdate(new TimeValue(f.At("8:00"), 999));

		// Restart: a fresh aggregator initializes against the now non-empty destination.
		using var aggregator2 = new AverageAggregator(f.Source, f.Dest);
		aggregator2.Initialize();

		// The manipulated fill record is preserved untouched (not trimmed, not regenerated)...
		f.AssertDestAtWithMinMax("8:00", 999, 999, 999);
		// ...and so are the surrounding completed fill records.
		f.AssertDestAtWithMinMax("7:00", 10, 10, 10);
		f.AssertDestAtWithMinMax("9:00", 10, 10, 10);
	}

	/// <summary>
	/// Builds the destination produced by aggregating the given source times (each with a distinct
	/// ascending value) live, without any restart, and returns the full destination range. Used as
	/// the reference a restart scenario must reproduce.
	/// </summary>
	private static List<TimeValue> BuildContinuous(params string[] addTimes)
	{
		using var reference = new SeriesFixture(
			destConfig: SeriesFixture.DefaultHourlyDestConfigWithMinMax());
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
