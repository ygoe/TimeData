using Unclassified.TimeData.Calculations;
using Unclassified.TimeData.Storage;

namespace Unclassified.TimeData.UnitTests.Calculations;

#pragma warning disable IDE0039 // Use local function instead of lambda expression

/// <summary>
/// Tests for the local times that a <see cref="ValueCalculation"/> accepts at its boundary
/// (calculations spec §3.14).
/// </summary>
/// <remarks>
/// The series created here use a custom time zone at UTC+5 without daylight saving time, so a
/// local time is its UTC time plus five hours on any date. A time with
/// <see cref="DateTimeKind.Unspecified"/> is read as local time in the series' time zone.
/// </remarks>
[TestClass]
public class ValueCalculationTimeZoneShould
{
	private static readonly TimeZoneInfo plusFive =
		TimeZoneInfo.CreateCustomTimeZone("Test+5", TimeSpan.FromHours(5), "Test+5", "Test+5");

	private static CalculationTriggerConfig SourceTriggered => new() { SourceTriggered = true };

	/// <summary>
	/// Checks that a source record at a local time produces its result at the matching UTC time.
	/// </summary>
	[TestMethod]
	public void AcceptLocalSourceRecordTimes()
	{
		using var f = new CalculationFixture();
		using var source = CreateLocalSeries(f, "src");
		var destination = f.Flexible("dst");
		CalculationInstruction instruction = (t, s) => s[source].Value;
		using var calculation = new ValueCalculation([source], destination, instruction, SourceTriggered);
		calculation.Initialize();

		source.AddOrUpdate(new TimeValue(Local(f, "11:00"), 10));

		Assert.AreEqual(10, destination.Get(f.At("6:00")).Value);
	}

	/// <summary>
	/// Checks that a tick at a local time evaluates and stamps the timer result at the matching UTC
	/// grid time.
	/// </summary>
	[TestMethod]
	public void AcceptLocalTickTime()
	{
		using var f = new CalculationFixture();
		using var destination = CreateLocalSeries(f, "dst");
		CalculationInstruction instruction = (t, s) => t.Hour;
		var triggers = new CalculationTriggerConfig { TimerInterval = Duration.Parse("PT1H") };
		using var calculation = new ValueCalculation([], destination, instruction, triggers);
		calculation.Initialize();

		calculation.Tick(Local(f, "11:30"));

		// Evaluated and stamped at 6:00 UTC
		Assert.AreEqual(6, destination.Get(f.At("6:00")).Value);
	}

	/// <summary>
	/// Checks that Recalculate from a local time rewrites only the records from the matching UTC
	/// time on.
	/// </summary>
	[TestMethod]
	public void AcceptLocalRecalculateTime()
	{
		using var f = new CalculationFixture();
		var source = f.Flexible("src");
		using var destination = CreateLocalSeries(f, "dst");
		destination.AddOrUpdate(new TimeValue(f.At("6:00"), 999));
		destination.AddOrUpdate(new TimeValue(f.At("7:00"), 999));
		source.AddOrUpdate(new TimeValue(f.At("6:00"), 10));
		source.AddOrUpdate(new TimeValue(f.At("7:00"), 20));
		CalculationInstruction instruction = (t, s) => s[source].Value;
		using var calculation = new ValueCalculation([source], destination, instruction, SourceTriggered);
		calculation.Initialize();

		calculation.Recalculate(Local(f, "12:00"));

		Assert.AreEqual(999, destination.Get(f.At("6:00")).Value);
		Assert.AreEqual(20, destination.Get(f.At("7:00")).Value);
	}

	private static FileFlexibleTimeSeries CreateLocalSeries(CalculationFixture f, string fileNamePrefix)
	{
		var config = new TimeSeriesConfig
		{
			StorageType = TimeSeriesStorageType.Float64,
			Interval = Duration.Parse("P1D"),
			Length = Duration.Parse("P7D"),
			TimeZone = plusFive,
		};
		return new FileFlexibleTimeSeries(f.TempDir.FullName, fileNamePrefix, config);
	}

	/// <summary>
	/// Gets a local time in the series' time zone, as an offset from the fixture anchor.
	/// </summary>
	private static DateTime Local(CalculationFixture f, string timeStr) =>
		DateTime.SpecifyKind(f.At(timeStr), DateTimeKind.Unspecified);
}
