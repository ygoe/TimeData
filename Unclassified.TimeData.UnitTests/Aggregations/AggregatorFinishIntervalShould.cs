using Unclassified.TimeData.Aggregations;
using Unclassified.TimeData.UnitTests.Helpers;

namespace Unclassified.TimeData.UnitTests.Aggregations;

/// <summary>
/// Tests for the non-virtual <see cref="Aggregator.FinishInterval"/> method on the abstract
/// <see cref="Aggregator"/> base class. A single concrete implementation is enough to exercise it;
/// <see cref="AverageAggregator"/> is used because it is the most common downsampling case and the
/// only one that emits distinct min/max values, which makes the assertions richer.
/// </summary>
[TestClass]
public class AggregatorFinishIntervalShould
{
	[TestMethod]
	public void ResumeFromLatestDestinationRecordForAbandonedSource()
	{
		// An abandoned source (no new records) whose last record is far in the past must not
		// regenerate the carry-forward fill that a previous run already wrote up to its "now".
		// After a restart, Initialize re-seeds the in-memory state back to the last source record,
		// so a naive FinishInterval would replay every interval from there to the new now - minutes
		// of work for a source whose last record is days old. Instead it resumes right after the
		// latest existing destination record and fills only the intervals that elapsed since.
		//
		// The optimized and naive paths produce the same output, so the skip-ahead is verified with
		// a sentinel: a value planted into an already-filled interval. It must survive both the
		// restart (Initialize keeps completed fill) and FinishInterval (which skips past it); a
		// full replay would overwrite it with the carried-forward value.

		using var f = new SeriesFixture();

		// First run: one source record on an interval boundary, then fill the gap up to 10:00.
		using (var aggregator = new AverageAggregator(f.Source, f.Dest))
		{
			aggregator.Initialize();
			f.AddSourceRecord("6:00", 10);
			aggregator.FinishInterval(f.At("10:00"));

			Assert.AreEqual(f.At("10:00"), aggregator.IntervalStart);
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10);
			f.AssertDestAtWithMinMax("9:00", 10, 10, 10);
		}

		// Plant a sentinel in an already-filled interval (completed, so it survives the restart).
		f.Dest.AddOrUpdate(new TimeValue(f.At("8:00"), 999));

		// Restart: a fresh aggregator re-seeds its interval state from the last source record
		// (6:00), then FinishInterval advances to a later "now".
		using (var aggregator = new AverageAggregator(f.Source, f.Dest))
		{
			aggregator.Initialize();
			aggregator.FinishInterval(f.At("13:00"));

			Assert.AreEqual(f.At("13:00"), aggregator.IntervalStart);
		}

		// The already-filled intervals were not regenerated (sentinel preserved, neighbours kept)...
		f.AssertDestAtWithMinMax("7:00", 10, 10, 10);
		f.AssertDestAtWithMinMax("8:00", 999, 999, 999);
		f.AssertDestAtWithMinMax("9:00", 10, 10, 10);
		// ...while the intervals after the latest existing destination record were filled.
		f.AssertDestAtWithMinMax("10:00", 10, 10, 10);
		f.AssertDestAtWithMinMax("11:00", 10, 10, 10);
		f.AssertDestAtWithMinMax("12:00", 10, 10, 10);
		f.AssertDestEmptyAt("13:00");
	}

	[TestMethod]
	public void ReprocessIncompleteLatestDestinationRecordOnResume()
	{
		// The resume skip-ahead may only skip past the latest destination record if it is complete:
		// a complete interval is final and will not change. An incomplete latest record means the
		// previous run stopped mid-interval (or only had a provisional value), so FinishInterval
		// must reprocess it rather than skip over it.

		using var f = new SeriesFixture();
		using (var aggregator = new AverageAggregator(f.Source, f.Dest))
		{
			aggregator.Initialize();
			f.AddSourceRecord("6:00", 10);
			aggregator.FinishInterval(f.At("8:00"));
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10);
			f.AssertDestAtWithMinMax("7:00", 10, 10, 10);
		}

		// Simulate a previous run that stopped mid-interval, leaving an incomplete trailing record
		// beyond the last source record (with a sentinel value the aggregation would never produce).
		f.Dest.AddOrUpdate(new TimeValue(f.At("8:00"), 999, TimeValueFlags.Incomplete));

		using (var aggregator = new AverageAggregator(f.Source, f.Dest))
		{
			aggregator.Initialize();
			aggregator.FinishInterval(f.At("10:00"));

			Assert.AreEqual(f.At("10:00"), aggregator.IntervalStart);
		}

		// The incomplete latest record (8:00) was reprocessed: the sentinel is replaced by the proper
		// carried-forward value and the Incomplete flag is cleared...
		f.AssertDestAtWithMinMax("8:00", 10, 10, 10);
		// ...the intervals after it were filled...
		f.AssertDestAtWithMinMax("9:00", 10, 10, 10);
		// ...and the completed records before it were left untouched.
		f.AssertDestAtWithMinMax("7:00", 10, 10, 10);
	}
}
