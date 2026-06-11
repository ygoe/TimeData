using Unclassified.TimeData.Aggregations;
using Unclassified.TimeData.UnitTests.Helpers;

namespace Unclassified.TimeData.UnitTests.Aggregations;

/// <summary>
/// Tests for how the abstract <see cref="Aggregator"/> base class reacts when the current last
/// source record is deleted while the aggregator stays connected (the only supported way to remove
/// source data; offline deletions are unsupported and need <see cref="Aggregator.Recalculate"/>). A
/// single concrete implementation is enough to exercise it; <see cref="AverageAggregator"/> is used
/// because it is the most common downsampling case and the only one that emits distinct min/max
/// values.
/// </summary>
[TestClass]
public class AggregatorSourceDeletionShould
{
	[TestMethod]
	public void TrimOrphanedDestinationRecordsWhenLastSourceRecordDeleted()
	{
		// Two source records far apart leave carry-forward fill in the destination intervals
		// between them. Deleting the later source record while connected orphans that fill (it only
		// existed because of the deleted record), so the aggregator must remove every destination
		// record beyond the new last source record. This is the live counterpart of the unsupported
		// offline deletion that Initialize deliberately does not clean up.

		using var f = new SeriesFixture();
		using var aggregator = new AverageAggregator(f.Source, f.Dest);
		aggregator.Initialize();

		f.AddSourceRecord("6:00", 10);
		f.AddSourceRecord("9:00", 50);

		// Pre-state: the gap between the two records is filled, and 9:00 holds the later record.
		f.AssertDestAtWithMinMax("6:00", 10, 10, 10);
		f.AssertDestAtWithMinMax("7:00", 10, 10, 10);
		f.AssertDestAtWithMinMax("8:00", 10, 10, 10);
		Assert.IsFalse(f.GetDestAt("9:00").IsEmpty, "expected a destination record at 9:00 before the deletion");

		// Delete the last source record while the aggregator is connected (fires RecordAdded).
		f.Source.AddOrUpdate(TimeValue.EmptyFor(f.At("9:00")));

		// Everything beyond the new last source record (6:00) is trimmed as orphaned...
		f.AssertDestEmptyAt("7:00");
		f.AssertDestEmptyAt("8:00");
		f.AssertDestEmptyAt("9:00");
		// ...while the surviving source record's interval is kept.
		f.AssertDestAtWithMinMax("6:00", 10, 10, 10);
	}
}
