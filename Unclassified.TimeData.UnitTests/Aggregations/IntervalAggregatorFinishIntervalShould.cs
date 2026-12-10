using Unclassified.TimeData.Aggregations;
using static Unclassified.TimeData.UnitTests.TestSupport.TestHelper;

namespace Unclassified.TimeData.UnitTests.Aggregations;

/// <summary>
/// Tests for the non-virtual <see cref="IntervalAggregator.FinishInterval"/> method on the abstract
/// <see cref="IntervalAggregator"/> base class. A single concrete implementation is enough to
/// exercise it; <see cref="AverageAggregator"/> is used because it is the most common downsampling
/// case and the only one that emits distinct min/max values, which makes the assertions richer.
/// </summary>
[TestClass]
public class IntervalAggregatorFinishIntervalShould
{
	/// <summary>
	/// Checks that FinishInterval running on another thread while records are added leaves the same
	/// destination records as a recalculation afterwards.
	/// </summary>
	[TestMethod]
	public async Task StayConsistentWhenFinishIntervalRunsConcurrentlyWithAdd()
	{
		using var f = new SeriesFixture(
			destConfig: SeriesFixture.DefaultHourlyDestConfigWithMinMax());
		using var aggregator = new AverageAggregator(f.Source, f.Dest);
		aggregator.Initialize();
		const int recordCount = 600;
		long latestTicks = f.At("0:00").Ticks;
		bool isWriting = true;

		var writer = Task.Run(() =>
		{
			for (int i = 0; i < recordCount; i++)
			{
				var time = f.At("0:00").AddMinutes(i * 2);
				f.Source.AddOrUpdate(new TimeValue(time, i % 7));
				Interlocked.Exchange(ref latestTicks, time.Ticks);
			}
			Volatile.Write(ref isWriting, false);
		});
		// The host's timer thread finishes the intervals up to the latest data
		var timer = Task.Run(() =>
		{
			while (Volatile.Read(ref isWriting))
			{
				aggregator.FinishInterval(new DateTime(Interlocked.Read(ref latestTicks), DateTimeKind.Utc));
			}
		});
		await Task.WhenAll(writer, timer);
		var concurrent = f.Dest.GetRange(DateTime.MinValue, DateTime.MaxValue).ToList();

		aggregator.Recalculate(f.At("0:00"));

		var recalculated = f.Dest.GetRange(DateTime.MinValue, DateTime.MaxValue).ToList();
		AssertRecordsWithMinMax(recalculated, concurrent);
	}

	/// <summary>
	/// An abandoned source (no new records) whose last record is far in the past must not regenerate
	/// the carry-forward fill a previous run already wrote. After a restart, FinishInterval resumes
	/// right after the latest existing destination record and fills only the intervals that elapsed
	/// since, instead of replaying every interval from the (much earlier) last source record.
	/// </summary>
	[TestMethod]
	public void ResumeFromLatestDestinationRecordForAbandonedSource()
	{
		using var f = new SeriesFixture(
			destConfig: SeriesFixture.DefaultHourlyDestConfigWithMinMax());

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

	/// <summary>
	/// The resume skip-ahead may only skip past the latest destination record if it is final (a
	/// finished interval will not change). A provisional latest record means the previous run
	/// stopped mid-interval or wrote only a provisional value, so FinishInterval must reprocess it
	/// rather than skip over it.
	/// </summary>
	[TestMethod]
	public void ReprocessProvisionalLatestDestinationRecordOnResume()
	{
		using var f = new SeriesFixture(
			destConfig: SeriesFixture.DefaultHourlyDestConfigWithMinMax());
		using (var aggregator = new AverageAggregator(f.Source, f.Dest))
		{
			aggregator.Initialize();
			f.AddSourceRecord("6:00", 10);
			aggregator.FinishInterval(f.At("8:00"));
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10);
			f.AssertDestAtWithMinMax("7:00", 10, 10, 10);
		}

		// Simulate a previous run that stopped mid-interval, leaving a provisional trailing record
		// beyond the last source record (with a sentinel value the aggregation would never produce).
		f.Dest.AddOrUpdate(new TimeValue(f.At("8:00"), 999, TimeValueFlags.Provisional));

		using (var aggregator = new AverageAggregator(f.Source, f.Dest))
		{
			aggregator.Initialize();
			aggregator.FinishInterval(f.At("10:00"));

			Assert.AreEqual(f.At("10:00"), aggregator.IntervalStart);
		}

		// The provisional latest record (8:00) was reprocessed: the sentinel is replaced by the
		// proper carried-forward value and the Provisional flag is cleared...
		f.AssertDestAtWithMinMax("8:00", 10, 10, 10);
		// ...the intervals after it were filled...
		f.AssertDestAtWithMinMax("9:00", 10, 10, 10);
		// ...and the completed records before it were left untouched.
		f.AssertDestAtWithMinMax("7:00", 10, 10, 10);
	}
}
