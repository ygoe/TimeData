using Unclassified.TimeData.Calculations;

namespace Unclassified.TimeData.UnitTests.Calculations;

#pragma warning disable IDE0039 // Use local function instead of lambda expression

/// <summary>
/// Tests for the source-triggering coalescing delay of <see cref="ValueCalculation"/> (calculations
/// spec §3.4). Folding is governed by the records' recorded times, not by when they physically
/// arrive: records whose recorded times fall within the delay collapse into one result stamped at
/// the latest; records spaced farther apart than the delay stay separate. The deterministic cases
/// use the back-fill replay (all records read at once) or flush the pending group with
/// <c>Tick</c>; two live cases use a short real-time delay.
/// </summary>
[TestClass]
public class ValueCalculationCoalescingShould
{
	private static readonly TimeSpan delay = TimeSpan.FromMilliseconds(300);

	private static CalculationTriggerConfig Coalescing => new()
	{
		SourceTriggered = true,
		CoalescingDelay = delay,
	};

	private static CalculationTriggerConfig CoalescingTenMinutes => new()
	{
		SourceTriggered = true,
		CoalescingDelay = TimeSpan.FromMinutes(10),
	};

	/// <summary>
	/// Checks that the back-fill merges records whose recorded times lie within the delay into one
	/// result at the latest of them.
	/// </summary>
	[TestMethod]
	public void MergeRecordsWithinDelayDuringBackFill()
	{
		using var f = new CalculationFixture();
		var source = f.Flexible("src");
		var destination = f.Flexible("dst");

		// Two records whose recorded times are within the 10-minute delay.
		source.AddOrUpdate(new TimeValue(f.At("6:00"), 10));
		source.AddOrUpdate(new TimeValue(f.At("6:05"), 20));

		CalculationInstruction instruction = (t, s) => s[source].Value;
		using var calculation = new ValueCalculation([source], destination, instruction, CoalescingTenMinutes);
		calculation.Initialize();

		// One result for the group, stamped at the latest recorded time with that moment's snapshot.
		Assert.IsTrue(destination.Get(f.At("6:00")).IsEmpty);
		Assert.AreEqual(20, destination.Get(f.At("6:05")).Value);
		Assert.HasCount(1, destination.GetRange(f.At("5:00"), f.At("7:00")));
	}

	/// <summary>
	/// Checks that the back-fill keeps records whose recorded times lie farther apart than the delay
	/// in separate results.
	/// </summary>
	[TestMethod]
	public void SeparateRecordsBeyondDelayDuringBackFill()
	{
		using var f = new CalculationFixture();
		var source = f.Flexible("src");
		var destination = f.Flexible("dst");

		// 30 minutes apart, beyond the 10-minute delay: two groups (the offline-backlog split).
		source.AddOrUpdate(new TimeValue(f.At("6:00"), 10));
		source.AddOrUpdate(new TimeValue(f.At("6:30"), 20));

		CalculationInstruction instruction = (t, s) => s[source].Value;
		using var calculation = new ValueCalculation([source], destination, instruction, CoalescingTenMinutes);
		calculation.Initialize();

		Assert.AreEqual(10, destination.Get(f.At("6:00")).Value);
		Assert.AreEqual(20, destination.Get(f.At("6:30")).Value);
		Assert.HasCount(2, destination.GetRange(f.At("5:00"), f.At("7:00")));
	}

	/// <summary>
	/// Two records added in quick succession with recorded times within the delay produce no result
	/// during the quiet window and exactly one merged result, stamped at the latest recorded time,
	/// after the window elapses.
	/// </summary>
	[TestMethod]
	public void MergeRecordsWithinDelayLive()
	{
		using var f = new CalculationFixture();
		var source = f.Flexible("src");
		var destination = f.Flexible("dst");
		CalculationInstruction instruction = (t, s) => s[source].Value;
		using var calculation = new ValueCalculation([source], destination, instruction, Coalescing);
		calculation.Initialize();

		var t1 = f.At("6:00:00.000");
		var t2 = f.At("6:00:00.200"); // 200 ms after t1 (recorded), within the 300 ms delay

		source.AddOrUpdate(new TimeValue(t1, 10));
		source.AddOrUpdate(new TimeValue(t2, 20));

		// During the quiet window nothing is produced yet.
		Assert.IsTrue(destination.Get(t1).IsEmpty);
		Assert.IsTrue(destination.Get(t2).IsEmpty);

		Thread.Sleep(800);

		// Exactly one merged result at the latest recorded time.
		Assert.IsTrue(destination.Get(t1).IsEmpty);
		Assert.AreEqual(20, destination.Get(t2).Value);
		Assert.HasCount(1, destination.GetRange(t1, t2));
	}

	/// <summary>
	/// When two records arrive together in wall-clock time but their recorded times are farther
	/// apart than the delay, they are not merged: grouping follows the recorded time. The older
	/// record's group closes immediately (nothing more can fold into it), so its result is present
	/// right away; the newer record's group still waits for its own quiet window, which a
	/// <c>Tick</c> ends here without waiting. This is the delayed-batch case of a source delivering
	/// several queued records at once.
	/// </summary>
	[TestMethod]
	public void NotMergeLiveRecordsWithTimestampGap()
	{
		using var f = new CalculationFixture();
		var source = f.Flexible("src");
		var destination = f.Flexible("dst");
		CalculationInstruction instruction = (t, s) => s[source].Value;
		using var calculation = new ValueCalculation([source], destination, instruction, Coalescing);
		calculation.Initialize();
		var tA = f.At("6:00:00.000");
		var tB = f.At("6:00:01.000"); // 1 second after tA (recorded), beyond the 300 ms delay

		source.AddOrUpdate(new TimeValue(tA, 10));
		source.AddOrUpdate(new TimeValue(tB, 20));

		// The older group is already closed and produced; the newer group still pends.
		Assert.AreEqual(10, destination.Get(tA).Value);
		Assert.IsTrue(destination.Get(tB).IsEmpty);
		calculation.Tick(tB);
		// Two separate results, one per recorded-time group.
		Assert.AreEqual(10, destination.Get(tA).Value);
		Assert.AreEqual(20, destination.Get(tB).Value);
		Assert.HasCount(2, destination.GetRange(tA, tB));
	}

	/// <summary>
	/// Checks that each live record within the delay restarts the quiet window, so the merged result
	/// appears only after the window has passed since the last record.
	/// </summary>
	[TestMethod]
	public void RestartQuietWindowOnEachRecordLive()
	{
		using var f = new CalculationFixture();
		var source = f.Flexible("src");
		var destination = f.Flexible("dst");
		CalculationInstruction instruction = (t, s) => s[source].Value;
		var triggers = new CalculationTriggerConfig
		{
			SourceTriggered = true,
			CoalescingDelay = TimeSpan.FromMilliseconds(500),
		};
		using var calculation = new ValueCalculation([source], destination, instruction, triggers);
		calculation.Initialize();
		var t1 = f.At("6:00:00.000");
		var t3 = f.At("6:00:00.300");

		// Arrivals 150 ms apart, each within the 500 ms delay of the previous one
		source.AddOrUpdate(new TimeValue(t1, 10));
		Thread.Sleep(150);
		source.AddOrUpdate(new TimeValue(f.At("6:00:00.150"), 20));
		Thread.Sleep(150);
		source.AddOrUpdate(new TimeValue(t3, 30));
		Thread.Sleep(300);

		// 600 ms after the first arrival, but only 300 ms after the last one
		Assert.IsEmpty(destination.GetRange(t1, t3));
		Thread.Sleep(700);
		Assert.AreEqual(30, destination.Get(t3).Value);
		Assert.HasCount(1, destination.GetRange(t1, t3));
	}

	/// <summary>
	/// Checks that records of different sources within the delay fold into one result with all
	/// their values.
	/// </summary>
	[TestMethod]
	public void FoldRecordsOfThreeSourcesIntoOneResult()
	{
		using var f = new CalculationFixture();
		var a = f.Flexible("a");
		var b = f.Flexible("b");
		var c = f.Flexible("c");
		var destination = f.Flexible("dst");
		CalculationInstruction instruction = (t, s) => s[a].Value + s[b].Value + s[c].Value;
		using var calculation = new ValueCalculation([a, b, c], destination, instruction, CoalescingTenMinutes);
		calculation.Initialize();
		a.AddOrUpdate(new TimeValue(f.At("6:00"), 1));
		b.AddOrUpdate(new TimeValue(f.At("6:02"), 2));
		c.AddOrUpdate(new TimeValue(f.At("6:04"), 3));

		// Evaluates the pending group without waiting for the real-time quiet window
		calculation.Tick(f.At("6:04"));

		Assert.AreEqual(6, destination.Get(f.At("6:04")).Value);
		Assert.HasCount(1, destination.GetRange(f.At("5:00"), f.At("7:00")));
	}
}
