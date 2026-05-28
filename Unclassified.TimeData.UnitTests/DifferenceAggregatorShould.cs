using Unclassified.TimeData.Aggregations;
using static Unclassified.TimeData.UnitTests.TestHelper;

namespace Unclassified.TimeData.UnitTests;

[TestClass]
public class DifferenceAggregatorShould
{
	private static TimeValue[] BuildCanonicalRecords(SeriesFixture f) =>
	[
		new TimeValue(f.At(0,  6,  0),  1),   // 0
		new TimeValue(f.At(0,  6,  6),  2),   // 1
		new TimeValue(f.At(0,  7,  0),  3),   // 2
		new TimeValue(f.At(0,  7, 30),  4),   // 3
		new TimeValue(f.At(0,  8,  0),  5),   // 4
		new TimeValue(f.At(0,  8, 15),  6),   // 5
		new TimeValue(f.At(0,  8, 30),  7),   // 6
		new TimeValue(f.At(0,  8, 30),  8),   // 7
		new TimeValue(f.At(0,  8, 15),  9),   // 8
		new TimeValue(f.At(0,  8, 45), 10),   // 9
		new TimeValue(f.At(0,  9, 15), 11),   // 10
		new TimeValue(f.At(0,  9, 30), 12),   // 11
		new TimeValue(f.At(0, 13, 30), 13),   // 12
		new TimeValue(f.At(0, 14,  0), 14),   // 13
		new TimeValue(f.At(0, 10, 12), 15),   // 14
		new TimeValue(f.At(0, 15, 45), 16),   // 15
	];

	[TestMethod]
	public void Aggregate()
	{
		using var f = new SeriesFixture();
		TimeValue[] records = BuildCanonicalRecords(f);

		using var aggregator = new DifferenceAggregator(f.Source, f.Dest, false, null, null);
		aggregator.Initialize();
		f.CaptureDestEvents();

		f.Step(0, records[0], _ =>
		{
			Assert.AreEqual(f.At(0, 6, 0), aggregator.IntervalStart);
			f.AssertDestEmptyAt(0, 6, 0);
		});
		f.Step(1, records[1], _ =>
		{
			Assert.AreEqual(f.At(0, 6, 0), aggregator.IntervalStart);
			Assert.AreEqual(f.Dest, f.LastEventSender);
			AssertRecordNoTime(new TimeValue(1, TimeValueFlags.Incomplete), f.LastAddedRecord);
			f.AssertDestAt(0, 6, 0, new TimeValue(1, TimeValueFlags.Incomplete));
		});
		f.Step(2, records[2], _ =>
		{
			Assert.AreEqual(f.At(0, 7, 0), aggregator.IntervalStart);
			f.AssertDestAt(0, 6, 0, new TimeValue(1));
			f.AssertDestAt(0, 7, 0, new TimeValue(1, TimeValueFlags.Incomplete));
		});
		f.Step(3, records[3], _ =>
		{
			Assert.AreEqual(f.At(0, 7, 0), aggregator.IntervalStart);
			f.AssertDestAt(0, 6, 0, new TimeValue(1));
			f.AssertDestAt(0, 7, 0, new TimeValue(2, TimeValueFlags.Incomplete));
		});
		f.Step(4, records[4], _ =>
		{
			Assert.AreEqual(f.At(0, 8, 0), aggregator.IntervalStart);
			f.AssertDestAt(0, 6, 0, new TimeValue(1));
			f.AssertDestAt(0, 7, 0, new TimeValue(2));
			f.AssertDestAt(0, 8, 0, new TimeValue(1, TimeValueFlags.Incomplete));
		});
		// step 5: no asserts in original test
		f.Step(5, records[5], _ => { });
		f.Step(6, records[6], _ =>
		{
			Assert.AreEqual(f.At(0, 8, 0), aggregator.IntervalStart);
			f.AssertDestAt(0, 8, 0, new TimeValue(3, TimeValueFlags.Incomplete));
		});
		f.Step(7, records[7], _ =>
		{
			Assert.AreEqual(f.At(0, 8, 0), aggregator.IntervalStart);
			f.AssertDestAt(0, 8, 0, new TimeValue(4, TimeValueFlags.Incomplete));
		});
		f.Step(8, records[8], _ =>
		{
			Assert.AreEqual(f.At(0, 8, 0), aggregator.IntervalStart);
			f.AssertDestAt(0, 8, 0, new TimeValue(4, TimeValueFlags.Incomplete));
		});
		f.Step(9, records[9], _ =>
		{
			Assert.AreEqual(f.At(0, 8, 0), aggregator.IntervalStart);
			f.AssertDestAt(0, 8, 0, new TimeValue(6, TimeValueFlags.Incomplete));
		});
		f.Step(10, records[10], _ =>
		{
			Assert.AreEqual(f.At(0, 9, 0), aggregator.IntervalStart);
			f.AssertDestAt(0, 8, 0, new TimeValue(6));
			f.AssertDestAt(0, 9, 0, new TimeValue(1, TimeValueFlags.Incomplete));
		});
		f.Step(11, records[11], _ =>
		{
			Assert.AreEqual(f.At(0, 9, 0), aggregator.IntervalStart);
			f.AssertDestAt(0, 9, 0, new TimeValue(2, TimeValueFlags.Incomplete));
		});
		f.Step(12, records[12], _ =>
		{
			Assert.AreEqual(f.At(0, 13, 0), aggregator.IntervalStart);
			f.AssertDestAt(0, 9, 0, new TimeValue(2));
			f.AssertDestEmptyAt(0, 10, 0);
			f.AssertDestEmptyAt(0, 11, 0);
			f.AssertDestEmptyAt(0, 12, 0);
			f.AssertDestAt(0, 13, 0, new TimeValue(1, TimeValueFlags.Incomplete));
			f.AssertDestEmptyAt(0, 14, 0);
		});
		f.Step(13, records[13], _ =>
		{
			Assert.AreEqual(f.At(0, 14, 0), aggregator.IntervalStart);
			f.AssertDestEmptyAt(0, 12, 0);
			f.AssertDestAt(0, 13, 0, new TimeValue(1));
			f.AssertDestAt(0, 14, 0, new TimeValue(1, TimeValueFlags.Incomplete));
		});
		f.Step(14, records[14], _ =>
		{
			Assert.AreEqual(f.At(0, 10, 0), aggregator.IntervalStart);
			f.AssertDestAt(0, 10, 0, new TimeValue(3));
			f.AssertDestEmptyAt(0, 11, 0);
			f.AssertDestEmptyAt(0, 12, 0);
			f.AssertDestAt(0, 13, 0, new TimeValue(-2));
		});
		f.Step(15, records[15], _ =>
		{
			Assert.AreEqual(f.At(0, 15, 0), aggregator.IntervalStart);
			f.AssertDestAt(0, 13, 0, new TimeValue(-2));
			f.AssertDestAt(0, 14, 0, new TimeValue(1));
			f.AssertDestAt(0, 15, 0, new TimeValue(2, TimeValueFlags.Incomplete));
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void Aggregate_RecordOlderThanLength_IsIgnored()
	{
		using var f = new SeriesFixture();
		TimeValue[] records = BuildCanonicalRecords(f);

		using var aggregator = new DifferenceAggregator(f.Source, f.Dest, false, null, null);
		aggregator.Initialize();

		foreach (var r in records)
		{
			f.Source.AddOrUpdate(r);
		}

		f.Source.AddOrUpdate(new TimeValue(f.At(-2, 4, 0), 17));

		Assert.AreEqual(f.At(0, 15, 0), aggregator.IntervalStart);
		Assert.IsTrue(f.GetDestAt(0, 1, 0).IsEmpty);
		Assert.IsTrue(f.GetDestAt(0, 5, 0).IsEmpty);
		AssertRecordNoTime(new TimeValue(1), f.GetDestAt(0, 6, 0));
	}

	[TestMethod]
	public void Aggregate_OutOfOrderEarlierTime_UpdatesPastIntervals()
	{
		using var f = new SeriesFixture();
		TimeValue[] records = BuildCanonicalRecords(f);

		using var aggregator = new DifferenceAggregator(f.Source, f.Dest, false, null, null);
		aggregator.Initialize();

		foreach (var r in records)
		{
			f.Source.AddOrUpdate(r);
		}
		f.Source.AddOrUpdate(new TimeValue(f.At(-2, 4, 0), 17));
		f.Source.AddOrUpdate(new TimeValue(f.At(0, 2, 0), 18));

		Assert.AreEqual(f.At(0, 2, 0), aggregator.IntervalStart);
		Assert.IsTrue(f.GetDestAt(0, 1, 0).IsEmpty);
		AssertRecordNoTime(new TimeValue(1), f.GetDestAt(0, 2, 0));
		Assert.IsTrue(f.GetDestAt(0, 3, 0).IsEmpty);
		Assert.IsTrue(f.GetDestAt(0, 4, 0).IsEmpty);
		Assert.IsTrue(f.GetDestAt(0, 5, 0).IsEmpty);
		AssertRecordNoTime(new TimeValue(-16), f.GetDestAt(0, 6, 0));
	}

	[TestMethod]
	public void AggregateWithMissing()
	{
		using var f = new SeriesFixture();
		TimeValue[] records =
		[
			new TimeValue(f.At(0,  6,  0),  1),                               // 0
			new TimeValue(f.At(0,  6,  6),  2, TimeValueFlags.Missing),       // 1
			new TimeValue(f.At(0,  6, 30),  3),                               // 2
			new TimeValue(f.At(0,  6, 45),  3),                               // 3
			new TimeValue(f.At(0,  7, 30),  4),                               // 4
			new TimeValue(f.At(0,  8,  0),  5, TimeValueFlags.Missing),       // 5
			new TimeValue(f.At(0,  8, 15),  6),                               // 6
			new TimeValue(f.At(0,  8, 45), 10, TimeValueFlags.Missing),       // 7
			new TimeValue(f.At(0, 10, 15), 11),                               // 8
			new TimeValue(f.At(0, 10, 20), 11),                               // 9
			new TimeValue(f.At(0, 11,  0), 12, TimeValueFlags.Missing),       // 10
			new TimeValue(f.At(0, 13,  0), 13),                               // 11
		];

		using var aggregator = new DifferenceAggregator(f.Source, f.Dest, false, null, null);
		aggregator.Initialize();

		f.Step(0, records[0], _ =>
		{
			Assert.AreEqual(f.At(0, 6, 0), aggregator.IntervalStart);
			f.AssertDestEmptyAt(0, 6, 0);
		});
		f.Step(1, records[1], _ =>
		{
			Assert.AreEqual(f.At(0, 6, 0), aggregator.IntervalStart);
			f.AssertDestEmptyAt(0, 6, 0);
		});
		f.Step(2, records[2], _ =>
		{
			Assert.AreEqual(f.At(0, 6, 0), aggregator.IntervalStart);
			f.AssertDestEmptyAt(0, 6, 0);
		});
		f.Step(3, records[3], _ =>
		{
			Assert.AreEqual(f.At(0, 6, 0), aggregator.IntervalStart);
			f.AssertDestAt(0, 6, 0, new TimeValue(0, TimeValueFlags.Incomplete));
		});
		f.Step(4, records[4], _ =>
		{
			Assert.AreEqual(f.At(0, 7, 0), aggregator.IntervalStart);
			f.AssertDestAt(0, 6, 0, new TimeValue(0, TimeValueFlags.Incomplete));
			f.AssertDestAt(0, 7, 0, new TimeValue(1, TimeValueFlags.Incomplete));
		});
		f.Step(5, records[5], _ =>
		{
			Assert.AreEqual(f.At(0, 8, 0), aggregator.IntervalStart);
			f.AssertDestAt(0, 7, 0, new TimeValue(1));
			f.AssertDestEmptyAt(0, 8, 0);
		});
		f.Step(6, records[6], _ =>
		{
			Assert.AreEqual(f.At(0, 8, 0), aggregator.IntervalStart);
			f.AssertDestEmptyAt(0, 8, 0);
		});
		f.Step(7, records[7], _ =>
		{
			Assert.AreEqual(f.At(0, 8, 0), aggregator.IntervalStart);
			f.AssertDestEmptyAt(0, 8, 0);
		});
		f.Step(8, records[8], _ =>
		{
			Assert.AreEqual(f.At(0, 10, 0), aggregator.IntervalStart);
			f.AssertDestEmptyAt(0, 8, 0);
			f.AssertDestEmptyAt(0, 9, 0);
			f.AssertDestEmptyAt(0, 10, 0);
		});
		f.Step(9, records[9], _ =>
		{
			Assert.AreEqual(f.At(0, 10, 0), aggregator.IntervalStart);
			f.AssertDestAt(0, 10, 0, new TimeValue(0, TimeValueFlags.Incomplete));

			// Simulate delay and finish current interval as the next one starts
			aggregator.FinishInterval(f.At(0, 11, 0));

			// TODO: First clean up TimeValueFlags, then aggregator, then this test
			//f.AssertDestAt(0, 10, 0, new TimeValue(0, TimeValueFlags.Incomplete));
		});
		f.Step(10, records[10], _ =>
		{
			Assert.AreEqual(f.At(0, 11, 0), aggregator.IntervalStart);
			f.AssertDestEmptyAt(0, 11, 0);
		});
		f.Step(11, records[11], _ =>
		{
			Assert.AreEqual(f.At(0, 13, 0), aggregator.IntervalStart);
			f.AssertDestEmptyAt(0, 11, 0);
			f.AssertDestEmptyAt(0, 12, 0);
			f.AssertDestEmptyAt(0, 13, 0);
		});

		f.AssertAllStepsPassed();
	}

	// TODO: Disabled test below this was copied from MinimumAggregatorShould and needs to be adapted for DifferenceAggregator
	//[TestMethod]
	public void AggregateWithRatingsAndFlags()
	{
		using var f = new SeriesFixture();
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

		using var aggregator = new DifferenceAggregator(f.Source, f.Dest, false, null, null);
		aggregator.Initialize();

		f.Step(0, records[0], _ =>
			f.AssertDestAtWithMinMax(0, 6, 0, new TimeValue(1, 1, 1, TimeValueFlags.Incomplete)));
		f.Step(1, records[1], _ =>
			f.AssertDestAtWithMinMax(0, 6, 0, new TimeValue(1, 1, 1, TimeValueFlags.Good | TimeValueFlags.Incomplete)));
		f.Step(2, records[2], _ =>
			f.AssertDestAtWithMinMax(0, 6, 0, new TimeValue(1, 1, 1, TimeValueFlags.Good | TimeValueFlags.Incomplete)));
		f.Step(3, records[3], _ =>
			f.AssertDestAtWithMinMax(0, 6, 0, new TimeValue(1, 1, 1, TimeValueFlags.Error | TimeValueFlags.Incomplete)));
		f.Step(4, records[4], _ =>
			f.AssertDestAtWithMinMax(0, 6, 0, new TimeValue(1, 1, 1, TimeValueFlags.Error | TimeValueFlags.Incomplete)));
		f.Step(5, records[5], _ =>
		{
			f.AssertDestAtWithMinMax(0, 6, 0, new TimeValue(1, 1, 1, TimeValueFlags.Error | TimeValueFlags.Incomplete));
			f.AssertDestAtWithMinMax(0, 7, 0, new TimeValue(1, 1, 1, TimeValueFlags.Warning | TimeValueFlags.Incomplete));
		});
		f.Step(6, records[6], _ =>
			f.AssertDestAtWithMinMax(0, 7, 0, new TimeValue(1, 1, 1, TimeValueFlags.Warning | TimeValueFlags.Incomplete)));
		f.Step(7, records[7], _ =>
			f.AssertDestAtWithMinMax(0, 7, 0, new TimeValue(1, 1, 1, TimeValueFlags.Warning | TimeValueFlags.Incomplete)));
		f.Step(8, records[8], _ =>
		{
			f.AssertDestAtWithMinMax(0, 7, 0, new TimeValue(1, 1, 1, TimeValueFlags.Warning | TimeValueFlags.Incomplete));
			f.AssertDestAtWithMinMax(0, 8, 0, new TimeValue(1, 1, 1, TimeValueFlags.Incomplete));
		});
		f.Step(9, records[9], _ =>
			f.AssertDestAtWithMinMax(0, 8, 0, new TimeValue(1, 1, 1, TimeValueFlags.Implausible | TimeValueFlags.Incomplete)));
		f.Step(10, records[10], _ =>
		{
			f.AssertDestAtWithMinMax(0, 8, 0, new TimeValue(1, 1, 1, TimeValueFlags.Implausible));
			f.AssertDestAtWithMinMax(0, 9, 0, new TimeValue(1, 1, 1, TimeValueFlags.Implausible));
			f.AssertDestAtWithMinMax(0, 10, 0, new TimeValue(1, 1, 1, TimeValueFlags.Implausible | TimeValueFlags.Incomplete));
		});

		f.AssertAllStepsPassed();
	}

	[TestMethod]
	public void AggregateExistingData()
	{
		using var f = new SeriesFixture();
		TimeValue[] records =
		[
			new TimeValue(f.At(0,  6,  0),  1),
			new TimeValue(f.At(0,  6,  6),  2),
			new TimeValue(f.At(0,  7,  0),  3),
			new TimeValue(f.At(0,  7, 30),  4),
			new TimeValue(f.At(0,  8,  0),  5),
			new TimeValue(f.At(0,  8, 15),  6),
			new TimeValue(f.At(0,  8, 30),  7),
			new TimeValue(f.At(0,  8, 30),  8),
			new TimeValue(f.At(0,  8, 15),  9),
			new TimeValue(f.At(0,  8, 45), 10),
			new TimeValue(f.At(0,  9, 15), 11),
			new TimeValue(f.At(0,  9, 30), 12),
			new TimeValue(f.At(0, 13, 30), 13),
			new TimeValue(f.At(0, 14,  0), 14),
			new TimeValue(f.At(0, 10, 12), 15),
			new TimeValue(f.At(0, 15, 45), 16),
			new TimeValue(f.At(-2, 4,  0), 17),
			new TimeValue(f.At(0,  2,  0), 18),
		];

		foreach (var record in records)
		{
			f.Source.AddOrUpdate(record);
		}

		using var aggregator = new DifferenceAggregator(f.Source, f.Dest, false, null, null);
		aggregator.Initialize();

		foreach (var record in records)
		{
			aggregator.Add(record);
		}

		Assert.IsTrue(f.GetDestAt(0, 1, 0).IsEmpty);
		AssertRecordNoTime(new TimeValue(1), f.GetDestAt(0, 2, 0));
		Assert.IsTrue(f.GetDestAt(0, 3, 0).IsEmpty);
		Assert.IsTrue(f.GetDestAt(0, 4, 0).IsEmpty);
		Assert.IsTrue(f.GetDestAt(0, 5, 0).IsEmpty);
		AssertRecordNoTime(new TimeValue(-16), f.GetDestAt(0, 6, 0));
		AssertRecordNoTime(new TimeValue(2), f.GetDestAt(0, 7, 0));
		AssertRecordNoTime(new TimeValue(6), f.GetDestAt(0, 8, 0));
		AssertRecordNoTime(new TimeValue(2), f.GetDestAt(0, 9, 0));
		AssertRecordNoTime(new TimeValue(3), f.GetDestAt(0, 10, 0));
		Assert.IsTrue(f.GetDestAt(0, 11, 0).IsEmpty);
		Assert.IsTrue(f.GetDestAt(0, 12, 0).IsEmpty);
		AssertRecordNoTime(new TimeValue(-2), f.GetDestAt(0, 13, 0));
		AssertRecordNoTime(new TimeValue(1), f.GetDestAt(0, 14, 0));
		AssertRecordNoTime(new TimeValue(2, TimeValueFlags.Incomplete), f.GetDestAt(0, 15, 0));
	}
}
