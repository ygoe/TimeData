using Unclassified.TimeData.Aggregations;
using Unclassified.TimeData.Storage;
using static Unclassified.TimeData.UnitTests.TestHelper;

namespace Unclassified.TimeData.UnitTests;

[TestClass]
public class DurationAggregatorShould
{
	private object? lastEventSender;
	private TimeValue lastAddedRecord;

	private void OnRecordAdded(object? sender, TimeValue record)
	{
		lastEventSender = sender;
		lastAddedRecord = record;
	}

	[TestMethod]
	public void Aggregate()
	{
		// Uses two destinations from one source — fixture covers the source + first dest; the
		// second dest is created locally with the same config.
		using var f = new SeriesFixture(destConfig: SeriesFixture.DefaultHourlyDestConfig());
		using var destGte5Series = new FixedTimeSeries(f.TempDir.FullName, "gte5_" + f.DestConfig.Interval.ToString(), f.DestConfig);
		// Rename the primary dest by attaching alongside via local alias for readability
		var destEq1Series = f.Dest;

		TimeValue[] records =
		[
			new TimeValue(f.At(0,  6,  0),  1),   // 0
			new TimeValue(f.At(0,  6,  6),  5),   // 1
			new TimeValue(f.At(0,  7,  0),  3),   // 2
			new TimeValue(f.At(0,  7, 30),  1),   // 3
			new TimeValue(f.At(0,  8,  0), 10),   // 4
			new TimeValue(f.At(0,  8, 15), 11),   // 5
			new TimeValue(f.At(0,  8, 30), 12),   // 6
			new TimeValue(f.At(0,  8, 30),  0),   // 7
			new TimeValue(f.At(0,  8, 15),  4),   // 8
			new TimeValue(f.At(0,  8, 45), 13),   // 9
			new TimeValue(f.At(0,  9, 15),  1),   // 10
			new TimeValue(f.At(0,  9, 30),  6),   // 11
			new TimeValue(f.At(0, 13, 30),  1),   // 12
			new TimeValue(f.At(0, 14,  0),  5),   // 13
			new TimeValue(f.At(0, 10, 12),  1),   // 14
			new TimeValue(f.At(0, 15, 45), 14),   // 15
		];

		using var aggregatorEq1 = new DurationAggregator(f.Source, destEq1Series, [(1, 1)]);
		using var aggregatorGte5 = new DurationAggregator(f.Source, destGte5Series, [(5, double.PositiveInfinity)]);
		aggregatorEq1.Initialize();
		aggregatorGte5.Initialize();
		destEq1Series.RecordAdded += OnRecordAdded;
		destGte5Series.RecordAdded += OnRecordAdded;

		TimeValue Eq1At(int d, int h, int m) => destEq1Series.Get(f.At(d, h, m));
		TimeValue Gte5At(int d, int h, int m) => destGte5Series.Get(f.At(d, h, m));

		f.Step(0, records[0], _ =>
		{
			Assert.AreEqual(f.At(0, 6, 0), aggregatorEq1.IntervalStart);
			Assert.AreEqual(destGte5Series, lastEventSender);
			AssertRecordNoTime(new TimeValue(0, TimeValueFlags.Incomplete), Eq1At(0, 6, 0));

			AssertRecordNoTime(new TimeValue(0, TimeValueFlags.Incomplete), lastAddedRecord);
			AssertRecordNoTime(new TimeValue(0, TimeValueFlags.Incomplete), Gte5At(0, 6, 0));
		});
		f.Step(1, records[1], _ =>
		{
			Assert.AreEqual(f.At(0, 6, 0), aggregatorEq1.IntervalStart);
			AssertRecordNoTime(new TimeValue(360, TimeValueFlags.Incomplete), Eq1At(0, 6, 0));

			AssertRecordNoTime(new TimeValue(0, TimeValueFlags.Incomplete), Gte5At(0, 6, 0));
		});
		f.Step(2, records[2], _ =>
		{
			Assert.AreEqual(f.At(0, 7, 0), aggregatorEq1.IntervalStart);
			AssertRecordNoTime(new TimeValue(6 * 60), Eq1At(0, 6, 0));
			AssertRecordNoTime(new TimeValue(0, TimeValueFlags.Incomplete), Eq1At(0, 7, 0));

			AssertRecordNoTime(new TimeValue(54 * 60), Gte5At(0, 6, 0));
			AssertRecordNoTime(new TimeValue(0, TimeValueFlags.Incomplete), Gte5At(0, 7, 0));
		});
		f.Step(3, records[3], _ =>
		{
			Assert.AreEqual(f.At(0, 7, 0), aggregatorEq1.IntervalStart);
			AssertRecordNoTime(new TimeValue(6 * 60), Eq1At(0, 6, 0));
			AssertRecordNoTime(new TimeValue(0, TimeValueFlags.Incomplete), Eq1At(0, 7, 0));

			AssertRecordNoTime(new TimeValue(54 * 60), Gte5At(0, 6, 0));
			AssertRecordNoTime(new TimeValue(0, TimeValueFlags.Incomplete), Gte5At(0, 7, 0));
		});
		f.Step(4, records[4], _ =>
		{
			Assert.AreEqual(f.At(0, 8, 0), aggregatorEq1.IntervalStart);
			AssertRecordNoTime(new TimeValue(6 * 60), Eq1At(0, 6, 0));
			AssertRecordNoTime(new TimeValue(30 * 60), Eq1At(0, 7, 0));
			AssertRecordNoTime(new TimeValue(0, TimeValueFlags.Incomplete), Eq1At(0, 8, 0));

			AssertRecordNoTime(new TimeValue(54 * 60), Gte5At(0, 6, 0));
			AssertRecordNoTime(new TimeValue(0), Gte5At(0, 7, 0));
			AssertRecordNoTime(new TimeValue(0, TimeValueFlags.Incomplete), Gte5At(0, 8, 0));
		});
		// step 5: no asserts in original test
		f.Step(5, records[5], _ => { });
		f.Step(6, records[6], _ =>
		{
			Assert.AreEqual(f.At(0, 8, 0), aggregatorEq1.IntervalStart);
			AssertRecordNoTime(new TimeValue(0, TimeValueFlags.Incomplete), Eq1At(0, 8, 0));

			AssertRecordNoTime(new TimeValue(30 * 60, TimeValueFlags.Incomplete), Gte5At(0, 8, 0));
		});
		f.Step(7, records[7], _ =>
		{
			Assert.AreEqual(f.At(0, 8, 0), aggregatorEq1.IntervalStart);
			AssertRecordNoTime(new TimeValue(0, TimeValueFlags.Incomplete), Eq1At(0, 8, 0));

			AssertRecordNoTime(new TimeValue(30 * 60, TimeValueFlags.Incomplete), Gte5At(0, 8, 0));
		});
		f.Step(8, records[8], _ =>
		{
			Assert.AreEqual(f.At(0, 8, 0), aggregatorEq1.IntervalStart);
			AssertRecordNoTime(new TimeValue(0, TimeValueFlags.Incomplete), Eq1At(0, 8, 0));

			AssertRecordNoTime(new TimeValue(15 * 60, TimeValueFlags.Incomplete), Gte5At(0, 8, 0));
		});
		f.Step(9, records[9], _ =>
		{
			Assert.AreEqual(f.At(0, 8, 0), aggregatorEq1.IntervalStart);
			AssertRecordNoTime(new TimeValue(0, TimeValueFlags.Incomplete), Eq1At(0, 8, 0));

			AssertRecordNoTime(new TimeValue(15 * 60, TimeValueFlags.Incomplete), Gte5At(0, 8, 0));
		});
		f.Step(10, records[10], _ =>
		{
			Assert.AreEqual(f.At(0, 9, 0), aggregatorEq1.IntervalStart);
			AssertRecordNoTime(new TimeValue(0), Eq1At(0, 8, 0));
			AssertRecordNoTime(new TimeValue(0, TimeValueFlags.Incomplete), Eq1At(0, 9, 0));

			AssertRecordNoTime(new TimeValue(30 * 60), Gte5At(0, 8, 0));
			AssertRecordNoTime(new TimeValue(15 * 60, TimeValueFlags.Incomplete), Gte5At(0, 9, 0));
		});
		f.Step(11, records[11], _ =>
		{
			Assert.AreEqual(f.At(0, 9, 0), aggregatorEq1.IntervalStart);
			AssertRecordNoTime(new TimeValue(15 * 60, TimeValueFlags.Incomplete), Eq1At(0, 9, 0));

			AssertRecordNoTime(new TimeValue(15 * 60, TimeValueFlags.Incomplete), Gte5At(0, 9, 0));
		});
		f.Step(12, records[12], _ =>
		{
			Assert.AreEqual(f.At(0, 13, 0), aggregatorEq1.IntervalStart);
			AssertRecordNoTime(new TimeValue(15 * 60), Eq1At(0, 9, 0));
			AssertRecordNoTime(new TimeValue(0), Eq1At(0, 10, 0));
			AssertRecordNoTime(new TimeValue(0), Eq1At(0, 11, 0));
			AssertRecordNoTime(new TimeValue(0), Eq1At(0, 12, 0));
			AssertRecordNoTime(new TimeValue(0, TimeValueFlags.Incomplete), Eq1At(0, 13, 0));
			Assert.IsTrue(Eq1At(0, 14, 0).IsEmpty);

			AssertRecordNoTime(new TimeValue(45 * 60), Gte5At(0, 9, 0));
			AssertRecordNoTime(new TimeValue(60 * 60), Gte5At(0, 10, 0));
			AssertRecordNoTime(new TimeValue(60 * 60), Gte5At(0, 11, 0));
			AssertRecordNoTime(new TimeValue(60 * 60), Gte5At(0, 12, 0));
			AssertRecordNoTime(new TimeValue(30 * 60, TimeValueFlags.Incomplete), Gte5At(0, 13, 0));
			Assert.IsTrue(Gte5At(0, 14, 0).IsEmpty);
		});
		f.Step(13, records[13], _ =>
		{
			Assert.AreEqual(f.At(0, 14, 0), aggregatorEq1.IntervalStart);
			AssertRecordNoTime(new TimeValue(0), Eq1At(0, 12, 0));
			AssertRecordNoTime(new TimeValue(30 * 60), Eq1At(0, 13, 0));
			AssertRecordNoTime(new TimeValue(0, TimeValueFlags.Incomplete), Eq1At(0, 14, 0));

			AssertRecordNoTime(new TimeValue(60 * 60), Gte5At(0, 12, 0));
			AssertRecordNoTime(new TimeValue(30 * 60), Gte5At(0, 13, 0));
			AssertRecordNoTime(new TimeValue(0, TimeValueFlags.Incomplete), Gte5At(0, 14, 0));
		});
		f.Step(14, records[14], _ =>
		{
			Assert.AreEqual(f.At(0, 10, 0), aggregatorEq1.IntervalStart);
			AssertRecordNoTime(new TimeValue(48 * 60), Eq1At(0, 10, 0));
			AssertRecordNoTime(new TimeValue(60 * 60), Eq1At(0, 11, 0));
			AssertRecordNoTime(new TimeValue(60 * 60), Eq1At(0, 12, 0));
			AssertRecordNoTime(new TimeValue(60 * 60), Eq1At(0, 13, 0));

			AssertRecordNoTime(new TimeValue(12 * 60), Gte5At(0, 10, 0));
			AssertRecordNoTime(new TimeValue(0), Gte5At(0, 11, 0));
			AssertRecordNoTime(new TimeValue(0), Gte5At(0, 12, 0));
			AssertRecordNoTime(new TimeValue(0), Gte5At(0, 13, 0));
		});
		f.Step(15, records[15], _ =>
		{
			Assert.AreEqual(f.At(0, 15, 0), aggregatorEq1.IntervalStart);
			AssertRecordNoTime(new TimeValue(60 * 60), Eq1At(0, 13, 0));
			AssertRecordNoTime(new TimeValue(0), Eq1At(0, 14, 0));
			AssertRecordNoTime(new TimeValue(0, TimeValueFlags.Incomplete), Eq1At(0, 15, 0));

			AssertRecordNoTime(new TimeValue(0), Gte5At(0, 13, 0));
			AssertRecordNoTime(new TimeValue(60 * 60), Gte5At(0, 14, 0));
			AssertRecordNoTime(new TimeValue(45 * 60, TimeValueFlags.Incomplete), Gte5At(0, 15, 0));
		});

		f.AssertAllStepsPassed();

		destGte5Series.RecordAdded -= OnRecordAdded;
	}

	[TestMethod]
	public void Aggregate_RecordOlderThanLength_IsIgnored()
	{
		using var f = new SeriesFixture(destConfig: SeriesFixture.DefaultHourlyDestConfig());
		using var destGte5Series = new FixedTimeSeries(f.TempDir.FullName, "gte5_" + f.DestConfig.Interval.ToString(), f.DestConfig);

		using var aggregatorEq1 = new DurationAggregator(f.Source, f.Dest, [(1, 1)]);
		using var aggregatorGte5 = new DurationAggregator(f.Source, destGte5Series, [(5, double.PositiveInfinity)]);
		aggregatorEq1.Initialize();
		aggregatorGte5.Initialize();

		TimeValue[] records =
		[
			new TimeValue(f.At(0,  6,  0),  1),
			new TimeValue(f.At(0,  6,  6),  5),
			new TimeValue(f.At(0,  7,  0),  3),
			new TimeValue(f.At(0,  7, 30),  1),
			new TimeValue(f.At(0,  8,  0), 10),
			new TimeValue(f.At(0,  8, 15), 11),
			new TimeValue(f.At(0,  8, 30), 12),
			new TimeValue(f.At(0,  8, 30),  0),
			new TimeValue(f.At(0,  8, 15),  4),
			new TimeValue(f.At(0,  8, 45), 13),
			new TimeValue(f.At(0,  9, 15),  1),
			new TimeValue(f.At(0,  9, 30),  6),
			new TimeValue(f.At(0, 13, 30),  1),
			new TimeValue(f.At(0, 14,  0),  5),
			new TimeValue(f.At(0, 10, 12),  1),
			new TimeValue(f.At(0, 15, 45), 14),
		];
		foreach (var r in records)
		{
			f.Source.AddOrUpdate(r);
		}

		f.Source.AddOrUpdate(new TimeValue(f.At(-2, 4, 0), 1));

		Assert.AreEqual(f.At(0, 15, 0), aggregatorEq1.IntervalStart);
		Assert.IsTrue(f.GetDestAt(0, 1, 0).IsEmpty);
		Assert.IsTrue(f.GetDestAt(0, 5, 0).IsEmpty);
		AssertRecordNoTime(new TimeValue(6 * 60), f.GetDestAt(0, 6, 0));

		Assert.IsTrue(destGte5Series.Get(f.At(0, 1, 0)).IsEmpty);
		Assert.IsTrue(destGte5Series.Get(f.At(0, 5, 0)).IsEmpty);
		AssertRecordNoTime(new TimeValue(54 * 60), destGte5Series.Get(f.At(0, 6, 0)));
	}

	[TestMethod]
	public void Aggregate_OutOfOrderEarlierTime_UpdatesPastIntervals()
	{
		using var f = new SeriesFixture(destConfig: SeriesFixture.DefaultHourlyDestConfig());
		using var destGte5Series = new FixedTimeSeries(f.TempDir.FullName, "gte5_" + f.DestConfig.Interval.ToString(), f.DestConfig);

		using var aggregatorEq1 = new DurationAggregator(f.Source, f.Dest, [(1, 1)]);
		using var aggregatorGte5 = new DurationAggregator(f.Source, destGte5Series, [(5, double.PositiveInfinity)]);
		aggregatorEq1.Initialize();
		aggregatorGte5.Initialize();

		TimeValue[] records =
		[
			new TimeValue(f.At(0,  6,  0),  1),
			new TimeValue(f.At(0,  6,  6),  5),
			new TimeValue(f.At(0,  7,  0),  3),
			new TimeValue(f.At(0,  7, 30),  1),
			new TimeValue(f.At(0,  8,  0), 10),
			new TimeValue(f.At(0,  8, 15), 11),
			new TimeValue(f.At(0,  8, 30), 12),
			new TimeValue(f.At(0,  8, 30),  0),
			new TimeValue(f.At(0,  8, 15),  4),
			new TimeValue(f.At(0,  8, 45), 13),
			new TimeValue(f.At(0,  9, 15),  1),
			new TimeValue(f.At(0,  9, 30),  6),
			new TimeValue(f.At(0, 13, 30),  1),
			new TimeValue(f.At(0, 14,  0),  5),
			new TimeValue(f.At(0, 10, 12),  1),
			new TimeValue(f.At(0, 15, 45), 14),
		];
		foreach (var r in records)
		{
			f.Source.AddOrUpdate(r);
		}
		f.Source.AddOrUpdate(new TimeValue(f.At(-2, 4, 0), 1));
		f.Source.AddOrUpdate(new TimeValue(f.At(0, 2, 0), 8));

		Assert.AreEqual(f.At(0, 2, 0), aggregatorEq1.IntervalStart);
		Assert.IsTrue(f.GetDestAt(0, 1, 0).IsEmpty);
		AssertRecordNoTime(new TimeValue(0), f.GetDestAt(0, 2, 0));
		AssertRecordNoTime(new TimeValue(0), f.GetDestAt(0, 3, 0));
		AssertRecordNoTime(new TimeValue(0), f.GetDestAt(0, 4, 0));
		AssertRecordNoTime(new TimeValue(0), f.GetDestAt(0, 5, 0));
		AssertRecordNoTime(new TimeValue(6 * 60), f.GetDestAt(0, 6, 0));

		Assert.IsTrue(destGte5Series.Get(f.At(0, 1, 0)).IsEmpty);
		AssertRecordNoTime(new TimeValue(60 * 60), destGte5Series.Get(f.At(0, 2, 0)));
		AssertRecordNoTime(new TimeValue(60 * 60), destGte5Series.Get(f.At(0, 3, 0)));
		AssertRecordNoTime(new TimeValue(60 * 60), destGte5Series.Get(f.At(0, 4, 0)));
		AssertRecordNoTime(new TimeValue(60 * 60), destGte5Series.Get(f.At(0, 5, 0)));
		AssertRecordNoTime(new TimeValue(54 * 60), destGte5Series.Get(f.At(0, 6, 0)));
	}

	[TestMethod]
	public void AggregateWithMissing()
	{
		using var f = new SeriesFixture(destConfig: SeriesFixture.DefaultHourlyDestConfig());

		TimeValue[] records =
		[
			new TimeValue(f.At(0,  6,  0), 1),                                  // 0
			new TimeValue(f.At(0,  6,  6), 1, TimeValueFlags.Missing),          // 1
			new TimeValue(f.At(0,  6, 30), 1),                                  // 2
			new TimeValue(f.At(0,  7, 30), 1),                                  // 3
			new TimeValue(f.At(0,  8,  0), 1, TimeValueFlags.Missing),          // 4
			new TimeValue(f.At(0,  8, 15), 1),                                  // 5
			new TimeValue(f.At(0,  8, 45), 1, TimeValueFlags.Missing),          // 6
			new TimeValue(f.At(0, 10, 15), 1),                                  // 7
		];

		using var aggregator = new DurationAggregator(f.Source, f.Dest, [(1, 1)]);
		aggregator.Initialize();

		f.Step(0, records[0], _ =>
		{
			Assert.AreEqual(f.At(0, 6, 0), aggregator.IntervalStart);
			f.AssertDestAt(0, 6, 0, new TimeValue(0, TimeValueFlags.Incomplete));
		});
		f.Step(1, records[1], _ =>
		{
			Assert.AreEqual(f.At(0, 6, 0), aggregator.IntervalStart);
			f.AssertDestAt(0, 6, 0, new TimeValue(6 * 60, TimeValueFlags.Incomplete));
		});
		f.Step(2, records[2], _ =>
		{
			Assert.AreEqual(f.At(0, 6, 0), aggregator.IntervalStart);
			f.AssertDestAt(0, 6, 0, new TimeValue(6 * 60, TimeValueFlags.Incomplete));
		});
		f.Step(3, records[3], _ =>
		{
			Assert.AreEqual(f.At(0, 7, 0), aggregator.IntervalStart);
			f.AssertDestAt(0, 6, 0, new TimeValue(36 * 60));
			f.AssertDestAt(0, 7, 0, new TimeValue(30 * 60, TimeValueFlags.Incomplete));
		});
		f.Step(4, records[4], _ =>
		{
			Assert.AreEqual(f.At(0, 8, 0), aggregator.IntervalStart);
			f.AssertDestAt(0, 7, 0, new TimeValue(60 * 60));
			f.AssertDestEmptyAt(0, 8, 0);
		});
		f.Step(5, records[5], _ =>
		{
			Assert.AreEqual(f.At(0, 8, 0), aggregator.IntervalStart);
			f.AssertDestAt(0, 8, 0, new TimeValue(0, TimeValueFlags.Incomplete));
		});
		f.Step(6, records[6], _ =>
		{
			Assert.AreEqual(f.At(0, 8, 0), aggregator.IntervalStart);
			f.AssertDestAt(0, 8, 0, new TimeValue(30 * 60, TimeValueFlags.Incomplete));
		});
		f.Step(7, records[7], _ =>
		{
			Assert.AreEqual(f.At(0, 10, 0), aggregator.IntervalStart);
			f.AssertDestAt(0, 8, 0, new TimeValue(30 * 60));
			f.AssertDestEmptyAt(0, 9, 0);
			f.AssertDestAt(0, 10, 0, new TimeValue(0, TimeValueFlags.Incomplete));
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void AggregateWithRatingsAndFlags()
	{
		using var f = new SeriesFixture(destConfig: SeriesFixture.DefaultHourlyDestConfig());

		TimeValue[] records =
		[
			new TimeValue(f.At(0, 6,  0), 1),                                   // 0
			new TimeValue(f.At(0, 6,  6), 1, TimeValueFlags.Good),              // 1
			new TimeValue(f.At(0, 6, 12), 1, TimeValueFlags.Missing),           // 2
			new TimeValue(f.At(0, 6, 30), 1, TimeValueFlags.Error),             // 3
			new TimeValue(f.At(0, 6, 45), 1, TimeValueFlags.Warning),           // 4
			new TimeValue(f.At(0, 7, 10), 1),                                   // 5
			new TimeValue(f.At(0, 7, 20), 1, TimeValueFlags.Incomplete),        // 6
			new TimeValue(f.At(0, 7, 30), 1),                                   // 7
			new TimeValue(f.At(0, 8,  0), 1),                                   // 8
			new TimeValue(f.At(0, 8, 10), 1, TimeValueFlags.Implausible),       // 9
			new TimeValue(f.At(0, 10, 15), 1),                                  // 10
		];

		using var aggregator = new DurationAggregator(f.Source, f.Dest, [(1, 1)]);
		aggregator.Initialize();

		// NOTE: Flags are not preserved by the DurationAggregator because its result is not the
		// source values but the source times and the flags only apply to the values and not the
		// times.
		f.Step(0, records[0], _ => f.AssertDestAt(0, 6, 0, new TimeValue(0, TimeValueFlags.Incomplete)));
		f.Step(1, records[1], _ => f.AssertDestAt(0, 6, 0, new TimeValue(6 * 60, TimeValueFlags.Incomplete)));
		f.Step(2, records[2], _ => f.AssertDestAt(0, 6, 0, new TimeValue(12 * 60, TimeValueFlags.Incomplete)));
		f.Step(3, records[3], _ => f.AssertDestAt(0, 6, 0, new TimeValue(12 * 60, TimeValueFlags.Incomplete)));
		f.Step(4, records[4], _ => f.AssertDestAt(0, 6, 0, new TimeValue(27 * 60, TimeValueFlags.Incomplete)));
		f.Step(5, records[5], _ =>
		{
			f.AssertDestAt(0, 6, 0, new TimeValue(42 * 60));
			f.AssertDestAt(0, 7, 0, new TimeValue(10 * 60, TimeValueFlags.Incomplete));
		});
		f.Step(6, records[6], _ => f.AssertDestAt(0, 7, 0, new TimeValue(20 * 60, TimeValueFlags.Incomplete)));
		f.Step(7, records[7], _ => f.AssertDestAt(0, 7, 0, new TimeValue(30 * 60, TimeValueFlags.Incomplete)));
		f.Step(8, records[8], _ =>
		{
			f.AssertDestAt(0, 7, 0, new TimeValue(60 * 60));
			f.AssertDestAt(0, 8, 0, new TimeValue(0, TimeValueFlags.Incomplete));
		});
		f.Step(9, records[9], _ => f.AssertDestAt(0, 8, 0, new TimeValue(10 * 60, TimeValueFlags.Incomplete)));
		f.Step(10, records[10], _ =>
		{
			f.AssertDestAt(0, 8, 0, new TimeValue(60 * 60));
			f.AssertDestAt(0, 9, 0, new TimeValue(60 * 60));
			f.AssertDestAt(0, 10, 0, new TimeValue(15 * 60, TimeValueFlags.Incomplete));
		});

		f.AssertAllStepsPassed();
	}
}
