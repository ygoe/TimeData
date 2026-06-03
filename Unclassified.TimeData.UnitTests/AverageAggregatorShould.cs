using Unclassified.TimeData.Aggregations;
using Unclassified.TimeData.Storage;
using Unclassified.TimeData.UnitTests.Helpers;
using static Unclassified.TimeData.UnitTests.Helpers.TestHelper;

namespace Unclassified.TimeData.UnitTests;

[TestClass]
public class AverageAggregatorShould
{
	// TODO: Add a test that aggregates with and without an intermediate level and compare the end result values

	[TestMethod]
	public void AggregateUnratedValues()
	{
		using var f = new SeriesFixture();
		using var aggregator = new AverageAggregator(f.Source, f.Dest);
		aggregator.Initialize();
		f.CaptureDestEvents();

		f.Step(1, "6:00", 20, _ =>
		{
			Assert.AreEqual(f.At("6:00"), aggregator.IntervalStart);
			f.AssertDestAtWithMinMax("6:00", 20, 20, 20, TimeValueFlags.Incomplete);
			// Test aggregator's RecordAdded event
			Assert.AreEqual(f.Dest, f.LastEventSender);
			AssertRecordWithMinMaxNoTime(new TimeValue(20, 20, 20, TimeValueFlags.Incomplete), f.LastAddedRecord);
		});
		f.Step(2, "6:30", 10, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 20, 10, 20, TimeValueFlags.Incomplete);
			// Test aggregator's RecordAdded event
			AssertRecordWithMinMaxNoTime(new TimeValue(20, 10, 20, TimeValueFlags.Incomplete), f.LastAddedRecord);
		});
		f.Step(3, "7:00", 40, _ =>
		{
			Assert.AreEqual(f.At("7:00"), aggregator.IntervalStart);
			f.AssertDestAtWithMinMax("6:00", 15, 10, 20);
			f.AssertDestAtWithMinMax("7:00", 40, 40, 40, TimeValueFlags.Incomplete);
		});
		f.Step(4, "7:30", 30, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 15, 10, 20);   // Unchanged
			f.AssertDestAtWithMinMax("7:00", 40, 30, 40, TimeValueFlags.Incomplete);
		});
		f.Step(5, "8:00", 50, _ =>
		{
			Assert.AreEqual(f.At("8:00"), aggregator.IntervalStart);
			f.AssertDestAtWithMinMax("7:00", 35, 30, 40);
			f.AssertDestAtWithMinMax("8:00", 50, 50, 50, TimeValueFlags.Incomplete);
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void AggregateRatedValues()
	{
		// Constant value 10 keeps the average trivial so the test is purely about the rating
		using var f = new SeriesFixture();
		using var aggregator = new AverageAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:00", 10, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10, TimeValueFlags.Incomplete);
		});
		f.Step(2, "6:15", 10, TimeValueFlags.Good, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10, TimeValueFlags.Good | TimeValueFlags.Incomplete);
		});
		f.Step(3, "6:30", 10, TimeValueFlags.Error, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10, TimeValueFlags.Error | TimeValueFlags.Incomplete);
		});
		f.Step(4, "6:45", 10, TimeValueFlags.Warning, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10, TimeValueFlags.Error | TimeValueFlags.Incomplete);
		});
		f.Step(5, "7:00", 10, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10, TimeValueFlags.Error);
			f.AssertDestAtWithMinMax("7:00", 10, 10, 10, TimeValueFlags.Incomplete);
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void AggregateValuesWithOtherFlags()
	{
		using var f = new SeriesFixture();
		using var aggregator = new AverageAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:00", 10, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10, TimeValueFlags.Incomplete);
		});
		f.Step(2, "6:15", 10, TimeValueFlags.Implausible, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10, TimeValueFlags.Implausible | TimeValueFlags.Incomplete);
		});
		f.Step(3, "6:30", 10, TimeValueFlags.Incomplete, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10, TimeValueFlags.Implausible | TimeValueFlags.Incomplete);
		});
		f.Step(4, "7:00", 10, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10, TimeValueFlags.Implausible | TimeValueFlags.Incomplete);
			f.AssertDestAtWithMinMax("7:00", 10, 10, 10, TimeValueFlags.Incomplete);
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void AggregateWithMissingRecordInInterval()
	{
		using var f = new SeriesFixture();
		using var aggregator = new AverageAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:00", 10, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10, TimeValueFlags.Incomplete);
		});
		// Values of Missing records are ignored completely
		f.Step(2, "6:30", 999, TimeValueFlags.Missing, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10, TimeValueFlags.Incomplete);
		});
		f.Step(3, "6:45", 10, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10, TimeValueFlags.Incomplete);
		});
		f.Step(4, "7:00", 10, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10, TimeValueFlags.Incomplete);
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void MarkIntervalMissingWhenAllRecordsMissing()
	{
		using var f = new SeriesFixture();
		using var aggregator = new AverageAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:00", 0, TimeValueFlags.Missing, _ =>
		{
			Assert.AreEqual(f.At("6:00"), aggregator.IntervalStart);
			f.AssertDestMissingAt("6:00");
		});
		f.Step(2, "6:30", 0, TimeValueFlags.Missing, _ =>
		{
			f.AssertDestMissingAt("6:00");
		});
		f.Step(3, "7:00", 10, _ =>
		{
			Assert.AreEqual(f.At("7:00"), aggregator.IntervalStart);
			f.AssertDestMissingAt("6:00");
			f.AssertDestAtWithMinMax("7:00", 10, 10, 10, TimeValueFlags.Incomplete);
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void CarryMissingForwardToFollowingIntervals()
	{
		using var f = new SeriesFixture();
		using var aggregator = new AverageAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:00", 10, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10, TimeValueFlags.Incomplete);
		});
		f.Step(2, "6:30", 0, TimeValueFlags.Missing, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10, TimeValueFlags.Incomplete);
		});
		f.Step(3, "9:00", 20, _ =>
		{
			Assert.AreEqual(f.At("9:00"), aggregator.IntervalStart);
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10, TimeValueFlags.Incomplete);
			// The last record before the empty intervals is missing, so the missing mark is carried
			// forward into them.
			f.AssertDestMissingAt("7:00");
			f.AssertDestMissingAt("8:00");
			f.AssertDestAtWithMinMax("9:00", 20, 20, 20, TimeValueFlags.Incomplete);
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void CarryForwardFromPreviousInterval()
	{
		// Records sit a few minutes into the interval so the previous interval's last value carries
		// into the next interval (a record exactly at the interval start would suppress that).
		using var f = new SeriesFixture();
		using var aggregator = new AverageAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:15", 10, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10, TimeValueFlags.Incomplete);
		});
		f.Step(2, "7:30", 20, _ =>
		{
			Assert.AreEqual(f.At("7:00"), aggregator.IntervalStart);
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10);
			// 7:00 holds the carried-forward 10 until 7:30; the just-added 20 has no weight yet.
			f.AssertDestAtWithMinMax("7:00", 10, 10, 20, TimeValueFlags.Incomplete);
		});
		f.Step(3, "8:30", 30, _ =>
		{
			Assert.AreEqual(f.At("8:00"), aggregator.IntervalStart);
			f.AssertDestAtWithMinMax("7:00", 15, 10, 20);
			f.AssertDestAtWithMinMax("8:00", 20, 20, 30, TimeValueFlags.Incomplete);
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void CarryForwardAcrossSkippedIntervals()
	{
		using var f = new SeriesFixture();
		using var aggregator = new AverageAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:15", 10, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10, TimeValueFlags.Incomplete);
		});
		f.Step(2, "9:30", 20, _ =>
		{
			Assert.AreEqual(f.At("9:00"), aggregator.IntervalStart);
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10);
			f.AssertDestAtWithMinMax("7:00", 10, 10, 10);
			f.AssertDestAtWithMinMax("8:00", 10, 10, 10);
			f.AssertDestAtWithMinMax("9:00", 10, 10, 20, TimeValueFlags.Incomplete);
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void CarryForwardPreservesRatingsAndFlags()
	{
		using var f = new SeriesFixture();
		using var aggregator = new AverageAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:15", 10, TimeValueFlags.Warning, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10, TimeValueFlags.Warning | TimeValueFlags.Incomplete);
		});
		f.Step(2, "8:30", 20, _ =>
		{
			// The carried-forward Warning record propagates its rating into the filled and the
			// following interval.
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10, TimeValueFlags.Warning);
			f.AssertDestAtWithMinMax("7:00", 10, 10, 10, TimeValueFlags.Warning);
			f.AssertDestAtWithMinMax("8:00", 10, 10, 20, TimeValueFlags.Warning | TimeValueFlags.Incomplete);
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void AggregateOutOfOrderRecordsWithinInterval()
	{
		using var f = new SeriesFixture();
		using var aggregator = new AverageAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:00", 10, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10, TimeValueFlags.Incomplete);
		});
		f.Step(2, "6:40", 40, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 10, 10, 40, TimeValueFlags.Incomplete);
		});
		// 6:20 arrives after 6:40 (out of order) but within the same interval: the interval
		// restarts and recomputes from all three source records.
		f.Step(3, "6:20", 20, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 15, 10, 40, TimeValueFlags.Incomplete);
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void FinishIntervalForcesCompletion()
	{
		using var f = new SeriesFixture();
		using var aggregator = new AverageAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:15", 10, _ =>
		{
			Assert.AreEqual(f.At("6:00"), aggregator.IntervalStart);
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10, TimeValueFlags.Incomplete);
		});
		aggregator.FinishInterval(f.At("7:00"));
		f.StepNoAdd(2, _ =>
		{
			Assert.AreEqual(f.At("7:00"), aggregator.IntervalStart);
			// 6:00 is now finished (Incomplete cleared); 7:00 opens as the carried-forward value.
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10);
			f.AssertDestAtWithMinMax("7:00", 10, 10, 10, TimeValueFlags.Incomplete);
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void SuppressCarryForwardForRecordAtIntervalStart()
	{
		using var f = new SeriesFixture();
		using var aggregator = new AverageAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "6:15", 10, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10, TimeValueFlags.Incomplete);
		});
		// 7:00 lands exactly on the interval start, so the previous interval's value is NOT carried
		// forward: 7:00 starts fresh at 20, not the carried 10.
		f.Step(2, "7:00", 20, _ =>
		{
			Assert.AreEqual(f.At("7:00"), aggregator.IntervalStart);
			f.AssertDestAtWithMinMax("6:00", 10, 10, 10);
			f.AssertDestAtWithMinMax("7:00", 20, 20, 20, TimeValueFlags.Incomplete);
		});

		f.AssertAllStepsPassed();
	}

	// TODO: Remove after reviewing above new tests
	//[TestMethod]
	public void Aggregate()
	{
		using var f = new SeriesFixture();

		using var aggregator = new AverageAggregator(f.Source, f.Dest);
		aggregator.Initialize();
		f.CaptureDestEvents();

		f.Step(0, "6:00", 1, _ =>
		{
			Assert.AreEqual(f.At("6:00"), aggregator.IntervalStart);
			Assert.AreEqual(f.Dest, f.LastEventSender);
			AssertRecordWithMinMaxNoTime(new TimeValue(1, 1, 1, TimeValueFlags.Incomplete), f.LastAddedRecord);
			f.AssertDestAtWithMinMax("6:00", 1, 1, 1, TimeValueFlags.Incomplete);
		});
		f.Step(1, "6:06", 2, _ =>
		{
			Assert.AreEqual(f.At("6:00"), aggregator.IntervalStart);
			AssertRecordWithMinMaxNoTime(new TimeValue(1, 1, 2, TimeValueFlags.Incomplete), f.LastAddedRecord);
			f.AssertDestAtWithMinMax("6:00", 1, 1, 2, TimeValueFlags.Incomplete);
		});
		f.Step(2, "7:00", 3, _ =>
		{
			Assert.AreEqual(f.At("7:00"), aggregator.IntervalStart);
			f.AssertDestAtWithMinMax("6:00", 1.9, 1, 2);
			f.AssertDestAtWithMinMax("7:00", 3, 3, 3, TimeValueFlags.Incomplete);
		});
		f.Step(3, "7:30", 4, _ =>
		{
			Assert.AreEqual(f.At("7:00"), aggregator.IntervalStart);
			f.AssertDestAtWithMinMax("6:00", 1.9, 1, 2);
			f.AssertDestAtWithMinMax("7:00", 3, 3, 4, TimeValueFlags.Incomplete);
		});
		f.Step(4, "8:00", 5, _ =>
		{
			Assert.AreEqual(f.At("8:00"), aggregator.IntervalStart);
			f.AssertDestAtWithMinMax("6:00", 1.9, 1, 2);
			f.AssertDestAtWithMinMax("7:00", 3.5, 3, 4);
			f.AssertDestAtWithMinMax("8:00", 5, 5, 5, TimeValueFlags.Incomplete);
		});
		// step 5: no asserts in original test, just advance state
		f.Step(5, "8:15", 6, _ => { });
		f.Step(6, "8:30", 7, _ =>
		{
			Assert.AreEqual(f.At("8:00"), aggregator.IntervalStart);
			f.AssertDestAtWithMinMax("8:00", 5.5, 5, 7, TimeValueFlags.Incomplete);
		});
		f.Step(7, "8:30", 8, _ =>
		{
			Assert.AreEqual(f.At("8:00"), aggregator.IntervalStart);
			f.AssertDestAtWithMinMax("8:00", 5.5, 5, 8, TimeValueFlags.Incomplete);
		});
		f.Step(8, "8:15", 9, _ =>
		{
			Assert.AreEqual(f.At("8:00"), aggregator.IntervalStart);
			f.AssertDestAtWithMinMax("8:00", 7, 5, 9, TimeValueFlags.Incomplete);
		});
		f.Step(9, "8:45", 10, _ =>
		{
			Assert.AreEqual(f.At("8:00"), aggregator.IntervalStart);
			f.AssertDestAtWithMinMax("8:00", 7 + 1.0 / 3, 5, 10, TimeValueFlags.Incomplete);
		});
		f.Step(10, "9:15", 11, _ =>
		{
			Assert.AreEqual(f.At("9:00"), aggregator.IntervalStart);
			f.AssertDestAtWithMinMax("8:00", 8, 5, 10);
			f.AssertDestAtWithMinMax("9:00", 10, 10, 11, TimeValueFlags.Incomplete);
		});
		f.Step(11, "9:30", 12, _ =>
		{
			Assert.AreEqual(f.At("9:00"), aggregator.IntervalStart);
			f.AssertDestAtWithMinMax("9:00", 10.5, 10, 12, TimeValueFlags.Incomplete);
		});
		f.Step(12, "13:30", 13, _ =>
		{
			Assert.AreEqual(f.At("13:00"), aggregator.IntervalStart);
			f.AssertDestAtWithMinMax("9:00", 11.25, 10, 12);
			f.AssertDestAtWithMinMax("10:00", 12, 12, 12);
			f.AssertDestAtWithMinMax("11:00", 12, 12, 12);
			f.AssertDestAtWithMinMax("12:00", 12, 12, 12);
			f.AssertDestAtWithMinMax("13:00", 12, 12, 13, TimeValueFlags.Incomplete);
			f.AssertDestEmptyAt("14:00");
		});
		f.Step(13, "14:00", 14, _ =>
		{
			Assert.AreEqual(f.At("14:00"), aggregator.IntervalStart);
			f.AssertDestAtWithMinMax("12:00", 12, 12, 12);
			f.AssertDestAtWithMinMax("13:00", 12.5, 12, 13);
			f.AssertDestAtWithMinMax("14:00", 14, 14, 14, TimeValueFlags.Incomplete);
		});
		f.Step(14, "10:12", 15, _ =>
		{
			Assert.AreEqual(f.At("10:00"), aggregator.IntervalStart);
			f.AssertDestAtWithMinMax("10:00", 14.4, 12, 15);
			f.AssertDestAtWithMinMax("11:00", 15, 15, 15);
			f.AssertDestAtWithMinMax("12:00", 15, 15, 15);
			f.AssertDestAtWithMinMax("13:00", 14, 13, 15);
		});
		f.Step(15, "15:45", 16, _ =>
		{
			Assert.AreEqual(f.At("15:00"), aggregator.IntervalStart);
			f.AssertDestAtWithMinMax("13:00", 14, 13, 15);
			f.AssertDestAtWithMinMax("14:00", 14, 14, 14);
			f.AssertDestAtWithMinMax("15:00", 14, 14, 16, TimeValueFlags.Incomplete);
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void IgnoreRecordOlderThanLength()
	{
		// Minimal scenario: establish state with one in-window record, then add a record from
		// before the destination's P1D length window and verify nothing changed.
		using var f = new SeriesFixture();
		using var aggregator = new AverageAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "10:15", 5, _ =>
		{
			Assert.AreEqual(f.At("10:00"), aggregator.IntervalStart);
			f.AssertDestAtWithMinMax("10:00", 5, 5, 5, TimeValueFlags.Incomplete);
		});
		f.Step(2, "-2.04:00", 99, _ =>
		{
			Assert.AreEqual(f.At("10:00"), aggregator.IntervalStart);
			f.AssertDestAtWithMinMax("10:00", 5, 5, 5, TimeValueFlags.Incomplete);
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void UpdatePastIntervalsWhenOutOfOrderEarlierTime()
	{
		// Minimal scenario: establish state at 10:15, then add an earlier in-window record at 5:15.
		// Aggregator must rewind IntervalStart to 5:00 and forward-fill intermediate intervals
		// with the earlier record's value (Average forward-fills empty intervals from the prior
		// last value).
		// Record times are deliberately a few minutes into each hour, NOT on the interval
		// boundary; otherwise the carry-forward of a previous interval's last value into the new
		// interval would not be exercised.
		using var f = new SeriesFixture();
		using var aggregator = new AverageAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(1, "10:15", 5, _ =>
		{
			Assert.AreEqual(f.At("10:00"), aggregator.IntervalStart);
		});
		f.Step(2, "5:15", 3, _ =>
		{
			Assert.AreEqual(f.At("5:00"), aggregator.IntervalStart);
			// 5:00 is finalized (no Incomplete) because LastSourceRecordTime stays at 10:15 after the
			// rewind; the aggregator sees a record after this interval, so it treats 5:00 as closed.
			f.AssertDestAtWithMinMax("5:00", 3, 3, 3);
			// 6:00 to 9:00 had no source records and get forward-filled by UpdateFollowingIntervals from
			// the rewind record's value.
			f.AssertDestAtWithMinMax("6:00", 3, 3, 3);
			f.AssertDestAtWithMinMax("7:00", 3, 3, 3);
			f.AssertDestAtWithMinMax("8:00", 3, 3, 3);
			f.AssertDestAtWithMinMax("9:00", 3, 3, 3);
			// 10:00 holds value=3, min=3, max=5. This is the correct (if subtle) semantics, not a bug:
			//   * The carry-forward value at the start of 10:00 is 3 (the last value seen, from 5:15).
			//   * The new record (10:15, value 5) just arrived, so the time elapsed since it is zero
			//     and it has no weight in the time-weighted average yet. Hence value=3, only the
			//     carry-forward contributes weight so far. The value will settle to the real weighted
			//     average once the next record arrives and gives the 5 a non-zero weight.
			//   * min/max consider the carry-forward value 3 from the previous interval as well as the
			//     in-interval value 5, so min = 3 and max = 5.
			// TODO: arguably this provisional state should carry the Incomplete flag (or eventually a
			// dedicated "preliminary" flag) but the current implementation leaves it Unrated. The test
			// asserts the actual current behavior; a future flag-handling pass may tighten this.
			f.AssertDestAtWithMinMax("10:00", 3, 3, 5);
		});

		f.AssertAllStepsPassed();
	}

	// TODO: Remove after reviewing above new tests
	//[TestMethod]
	public void AggregateWithMissing()
	{
		using var f = new SeriesFixture();
		using var aggregator = new AverageAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(0, "6:00", 1, _ =>
		{
			Assert.AreEqual(f.At("6:00"), aggregator.IntervalStart);
			f.AssertDestAtWithMinMax("6:00", 1, 1, 1, TimeValueFlags.Incomplete);
		});
		f.Step(1, "6:06", 2, TimeValueFlags.Missing, _ =>
		{
			Assert.AreEqual(f.At("6:00"), aggregator.IntervalStart);
			f.AssertDestAtWithMinMax("6:00", 1, 1, 1, TimeValueFlags.Incomplete);
		});
		f.Step(2, "6:30", 3, _ =>
		{
			Assert.AreEqual(f.At("6:00"), aggregator.IntervalStart);
			f.AssertDestAtWithMinMax("6:00", 1, 1, 3, TimeValueFlags.Incomplete);
		});
		f.Step(3, "7:30", 4, _ =>
		{
			Assert.AreEqual(f.At("7:00"), aggregator.IntervalStart);
			f.AssertDestAtWithMinMax("6:00", 2 + 2.0 / 3, 1, 3, TimeValueFlags.Incomplete);
			f.AssertDestAtWithMinMax("7:00", 3, 3, 4, TimeValueFlags.Incomplete);
		});
		f.Step(4, "8:00", 5, TimeValueFlags.Missing, _ =>
		{
			Assert.AreEqual(f.At("8:00"), aggregator.IntervalStart);
			f.AssertDestAtWithMinMax("7:00", 3.5, 3, 4);
			f.AssertDestMissingAt("8:00");
		});
		f.Step(5, "8:15", 6, _ =>
		{
			Assert.AreEqual(f.At("8:00"), aggregator.IntervalStart);
			f.AssertDestAtWithMinMax("8:00", 6, 6, 6, TimeValueFlags.Incomplete);
		});
		f.Step(6, "8:45", 7, TimeValueFlags.Missing, _ =>
		{
			Assert.AreEqual(f.At("8:00"), aggregator.IntervalStart);
			f.AssertDestAtWithMinMax("8:00", 6, 6, 6, TimeValueFlags.Incomplete);
		});
		f.Step(7, "10:15", 8, step =>
		{
			Assert.AreEqual(f.At("10:00"), aggregator.IntervalStart);
			f.AssertDestAtWithMinMax("8:00", 6, 6, 6, TimeValueFlags.Incomplete);
			f.AssertDestMissingAt("9:00");
			f.AssertDestAtWithMinMax("10:00", 8, 8, 8, TimeValueFlags.Incomplete);

			// Simulate delay and finish current interval as the next one starts
			aggregator.FinishInterval(f.At("11:00"));

			f.AssertDestAtWithMinMax("11:00", 8, 8, 8, TimeValueFlags.Incomplete);
		});
		f.Step(8, "11:00", 9, TimeValueFlags.Missing, _ =>
		{
			Assert.AreEqual(f.At("11:00"), aggregator.IntervalStart);
			f.AssertDestMissingAt("11:00");
		});
		f.Step(9, "13:00", 10, _ =>
		{
			Assert.AreEqual(f.At("13:00"), aggregator.IntervalStart);
			f.AssertDestMissingAt("11:00");
			f.AssertDestMissingAt("12:00");
			// NOTE: For an empty interval after a missing record, the empty record would be more
			// suitable, but that's way harder to generate, so we just keep the missing rating
			// forever until some value appears again.
			f.AssertDestAtWithMinMax("13:00", 10, 10, 10, TimeValueFlags.Incomplete);
		});

		f.AssertAllStepsPassed();
	}

	// TODO: Remove after reviewing above new tests
	//[TestMethod]
	public void AggregateWithRatingsAndFlags()
	{
		using var f = new SeriesFixture();
		using var aggregator = new AverageAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.Step(0, "6:00", 1, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 1, 1, 1, TimeValueFlags.Incomplete);
		});
		f.Step(1, "6:06", 1, TimeValueFlags.Good, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 1, 1, 1, TimeValueFlags.Good | TimeValueFlags.Incomplete);
		});
		f.Step(2, "6:12", 1, TimeValueFlags.Missing, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 1, 1, 1, TimeValueFlags.Good | TimeValueFlags.Incomplete);
		});
		f.Step(3, "6:30", 1, TimeValueFlags.Error, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 1, 1, 1, TimeValueFlags.Error | TimeValueFlags.Incomplete);
		});
		f.Step(4, "6:45", 1, TimeValueFlags.Warning, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 1, 1, 1, TimeValueFlags.Error | TimeValueFlags.Incomplete);
		});
		f.Step(5, "7:10", 1, _ =>
		{
			f.AssertDestAtWithMinMax("6:00", 1, 1, 1, TimeValueFlags.Error | TimeValueFlags.Incomplete);
			f.AssertDestAtWithMinMax("7:00", 1, 1, 1, TimeValueFlags.Warning | TimeValueFlags.Incomplete);
		});
		f.Step(6, "7:20", 1, TimeValueFlags.Incomplete, _ =>
		{
			f.AssertDestAtWithMinMax("7:00", 1, 1, 1, TimeValueFlags.Warning | TimeValueFlags.Incomplete);
		});
		f.Step(7, "7:30", 1, _ =>
		{
			f.AssertDestAtWithMinMax("7:00", 1, 1, 1, TimeValueFlags.Warning | TimeValueFlags.Incomplete);
		});
		f.Step(8, "8:00", 1, _ =>
		{
			f.AssertDestAtWithMinMax("7:00", 1, 1, 1, TimeValueFlags.Warning | TimeValueFlags.Incomplete);
			f.AssertDestAtWithMinMax("8:00", 1, 1, 1, TimeValueFlags.Incomplete);
		});
		f.Step(9, "8:10", 1, TimeValueFlags.Implausible, _ =>
		{
			f.AssertDestAtWithMinMax("8:00", 1, 1, 1, TimeValueFlags.Implausible | TimeValueFlags.Incomplete);
		});
		f.Step(10, "10:15", 1, _ =>
		{
			f.AssertDestAtWithMinMax("8:00", 1, 1, 1, TimeValueFlags.Implausible);
			f.AssertDestAtWithMinMax("9:00", 1, 1, 1, TimeValueFlags.Implausible);
			f.AssertDestAtWithMinMax("10:00", 1, 1, 1, TimeValueFlags.Implausible | TimeValueFlags.Incomplete);
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void AggregateExistingData()
	{
		// Records iterated twice (once to seed source, once to feed aggregator post-Initialize),
		// so a local array beats inlining 18 records twice.
		using var f = new SeriesFixture();
		TimeValue[] records =
		[
			new TimeValue(f.At("6:00"),     1),
			new TimeValue(f.At("6:06"),     2),
			new TimeValue(f.At("7:00"),     3),
			new TimeValue(f.At("7:30"),     4),
			new TimeValue(f.At("8:00"),     5),
			new TimeValue(f.At("8:15"),     6),
			new TimeValue(f.At("8:30"),     7),
			new TimeValue(f.At("8:30"),     8),
			new TimeValue(f.At("8:15"),     9),
			new TimeValue(f.At("8:45"),    10),
			new TimeValue(f.At("9:15"),    11),
			new TimeValue(f.At("9:30"),    12),
			new TimeValue(f.At("13:30"),   13),
			new TimeValue(f.At("14:00"),   14),
			new TimeValue(f.At("10:12"),   15),
			new TimeValue(f.At("15:45"),   16),
			new TimeValue(f.At("-2.04:00"), 17),
			new TimeValue(f.At("2:00"),    18),
		];

		foreach (var record in records)
		{
			f.Source.AddOrUpdate(record);
		}

		using var aggregator = new AverageAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		foreach (var record in records)
		{
			aggregator.Add(record);
		}

		f.AssertDestEmptyAt("1:00");
		f.AssertDestAtWithMinMax("2:00", 18, 18, 18);
		f.AssertDestAtWithMinMax("3:00", 18, 18, 18);
		f.AssertDestAtWithMinMax("4:00", 18, 18, 18);
		f.AssertDestAtWithMinMax("5:00", 18, 18, 18);
		f.AssertDestAtWithMinMax("6:00", 1.9, 1, 2);
		f.AssertDestAtWithMinMax("7:00", 3.5, 3, 4);
		f.AssertDestAtWithMinMax("8:00", 8, 5, 10);
		f.AssertDestAtWithMinMax("9:00", 11.25, 10, 12);
		f.AssertDestAtWithMinMax("10:00", 14.4, 12, 15);
		f.AssertDestAtWithMinMax("11:00", 15, 15, 15);
		f.AssertDestAtWithMinMax("12:00", 15, 15, 15);
		f.AssertDestAtWithMinMax("13:00", 14, 13, 15);
		f.AssertDestAtWithMinMax("14:00", 14, 14, 14);
		f.AssertDestAtWithMinMax("15:00", 14, 14, 16, TimeValueFlags.Incomplete);
	}

	[TestMethod]
	public void AggregateTwoLevels()
	{
		using var tempDir = new TempDirectory();
		var sourceConfig = new TimeSeriesConfig()
		{
			StorageType = TimeSeriesStorageType.Float64,
			Interval = Duration.Parse("P1D"),
			Length = Duration.Parse("P7D")
		};
		var dest1Config = new TimeSeriesConfig()
		{
			StorageType = TimeSeriesStorageType.Float64,
			Interval = Duration.Parse("PT1M"),
			Length = Duration.Parse("P1D"),
			HasMinMaxValues = true
		};
		var dest2Config = new TimeSeriesConfig()
		{
			StorageType = TimeSeriesStorageType.Float64,
			Interval = Duration.Parse("PT5M"),
			Length = Duration.Parse("P1D"),
			HasMinMaxValues = true
		};
		var startTime = TestAnchorDate.AddHours(9);

		using var sourceSeries = new FlexibleTimeSeries(tempDir.FullName, "src_", sourceConfig);
		using var dest1Series = new FixedTimeSeries(tempDir.FullName, dest1Config.Interval.ToString(), dest1Config);
		using var dest2Series = new FixedTimeSeries(tempDir.FullName, dest2Config.Interval.ToString(), dest2Config);

		using var aggregator1 = new AverageAggregator(sourceSeries, dest1Series);
		using var aggregator2 = new AverageAggregator(dest1Series, dest2Series);
		aggregator1.Initialize();
		aggregator2.Initialize();

		for (var time = startTime; time <= startTime.AddHours(40); time += TimeSpan.FromSeconds(15))
		{
			double value = Math.Sin(time.TimeOfDay.TotalSeconds / 86400 * (2 * Math.PI)) * 50 + 50;
			var record = new TimeValue(time, value);
			sourceSeries.AddOrUpdate(record);
		}

		var prevRecord = TimeValue.Empty;
		foreach (var record in dest1Series.GetRange(DateTime.MinValue, DateTime.MaxValue))
		{
			if (!prevRecord.IsEmpty)
			{
				Assert.AreNotEqual(prevRecord.Value, record.Value);
				Assert.IsTrue(Math.Abs(record.Value - prevRecord.Value) < 0.25);
			}
			prevRecord = record;
		}

		prevRecord = TimeValue.Empty;
		foreach (var record in dest2Series.GetRange(DateTime.MinValue, DateTime.MaxValue))
		{
			if (!prevRecord.IsEmpty)
			{
				Assert.AreNotEqual(prevRecord.Value, record.Value);
				Assert.IsTrue(Math.Abs(record.Value - prevRecord.Value) < 1.1);
			}
			prevRecord = record;
		}
	}

	[TestMethod]
	public void AggregateTwoLevelsWithMissing()
	{
		using var tempDir = new TempDirectory();
		var sourceConfig = new TimeSeriesConfig()
		{
			StorageType = TimeSeriesStorageType.Float64,
			Interval = Duration.Parse("P1D"),
			Length = Duration.Parse("P7D")
		};
		var dest1Config = new TimeSeriesConfig()
		{
			StorageType = TimeSeriesStorageType.Float64,
			Interval = Duration.Parse("PT1M"),
			Length = Duration.Parse("P1D")
		};
		var dest2Config = new TimeSeriesConfig()
		{
			StorageType = TimeSeriesStorageType.Float64,
			Interval = Duration.Parse("PT5M"),
			Length = Duration.Parse("P1D")
		};
		var startTime = TestAnchorDate.AddHours(9);

		using var sourceSeries = new FlexibleTimeSeries(tempDir.FullName, "src_", sourceConfig);
		using var dest1Series = new FixedTimeSeries(tempDir.FullName, dest1Config.Interval.ToString(), dest1Config);
		using var dest2Series = new FixedTimeSeries(tempDir.FullName, dest2Config.Interval.ToString(), dest2Config);

		using var aggregator1 = new AverageAggregator(sourceSeries, dest1Series);
		using var aggregator2 = new AverageAggregator(dest1Series, dest2Series);
		aggregator1.Initialize();
		aggregator2.Initialize();

		int count = 0;
		for (var time = startTime; time <= startTime.AddMinutes(60); time += TimeSpan.FromSeconds(30))
		{
			count++;
			TimeValue record = default;
			if (time.Minute < 16 || time.Minute >= 40)
			{
				record = new TimeValue(time, count);
				sourceSeries.AddOrUpdate(record);
			}
			else if (time.Minute == 16 && time.Second == 0)
			{
				record = new TimeValue(time, 0, TimeValueFlags.Missing);
				sourceSeries.AddOrUpdate(record);
			}

			if (record != default)
			{
				var currentDest1Record = dest1Series.GetLatest(time, 1).First();
				Assert.AreEqual(record.IsMissing, currentDest1Record.IsMissing);

				var currentDest2Record = dest2Series.GetLatest(time, 1).First();
				if (time.Minute < 16)
				{
					Assert.IsFalse(currentDest2Record.IsMissing);
				}
				else if (time.Minute < 20)
				{
					Assert.IsFalse(currentDest2Record.IsMissing);
					Assert.IsTrue(currentDest2Record.Flags.HasFlag(TimeValueFlags.Incomplete));
				}
				else if (time.Minute < 40)
				{
					Assert.IsTrue(currentDest2Record.IsMissing);
				}
				else
				{
					Assert.IsFalse(currentDest2Record.IsMissing);
				}
			}
		}

		// Check destination 1 missing range
		var dest1Record = dest1Series.Get(startTime.AddMinutes(0));
		Assert.IsFalse(dest1Record.IsMissing);

		dest1Record = dest1Series.Get(startTime.AddMinutes(15));
		Assert.IsFalse(dest1Record.IsMissing);
		Assert.IsFalse(dest1Record.Flags.HasFlag(TimeValueFlags.Incomplete));

		dest1Record = dest1Series.Get(startTime.AddMinutes(16));
		Assert.IsTrue(dest1Record.IsMissing);

		dest1Record = dest1Series.Get(startTime.AddMinutes(17));
		Assert.IsTrue(dest1Record.IsMissing);

		dest1Record = dest1Series.Get(startTime.AddMinutes(39));
		Assert.IsTrue(dest1Record.IsMissing);

		dest1Record = dest1Series.Get(startTime.AddMinutes(40));
		Assert.IsFalse(dest1Record.IsMissing);

		// Check destination 2 missing range
		var dest2Record = dest2Series.Get(startTime.AddMinutes(0));
		Assert.IsFalse(dest2Record.IsMissing);

		dest2Record = dest2Series.Get(startTime.AddMinutes(10));
		Assert.IsFalse(dest2Record.IsMissing);
		Assert.IsFalse(dest2Record.Flags.HasFlag(TimeValueFlags.Incomplete));

		dest2Record = dest2Series.Get(startTime.AddMinutes(15));
		Assert.IsFalse(dest2Record.IsMissing);
		Assert.IsTrue(dest2Record.Flags.HasFlag(TimeValueFlags.Incomplete));

		dest2Record = dest2Series.Get(startTime.AddMinutes(20));
		Assert.IsTrue(dest2Record.IsMissing);

		dest2Record = dest2Series.Get(startTime.AddMinutes(25));
		Assert.IsTrue(dest2Record.IsMissing);

		dest2Record = dest2Series.Get(startTime.AddMinutes(35));
		Assert.IsTrue(dest2Record.IsMissing);

		dest2Record = dest2Series.Get(startTime.AddMinutes(40));
		Assert.IsFalse(dest2Record.IsMissing);
	}
}
