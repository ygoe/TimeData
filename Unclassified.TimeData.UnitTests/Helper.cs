using Unclassified.TimeData.Storage;

namespace Unclassified.TimeData.UnitTests;

internal class TempDirectory : IDisposable
{
	private readonly DirectoryInfo dirInfo;

	public TempDirectory()
	{
		dirInfo = Directory.CreateTempSubdirectory();
	}

	public string FullName => dirInfo.FullName;

	public void Dispose()
	{
		dirInfo.Delete(true);
	}
}

internal static class TestHelper
{
	/// <summary>
	/// UTC date used as the time anchor for tests. Resolves to today's UTC date. The aggregator
	/// uses <c>DateTime.UtcNow - destination.Config.Length</c> as the lower replay bound during
	/// <c>Initialize</c>, so a hard-coded past anchor would fall outside the window and tests would
	/// silently see no replay. Prefer this over <see cref="DateTime.UtcNow"/> directly so the call
	/// site can be tightened later (e.g. if the aggregator gains an injectable clock).
	/// </summary>
	public static DateTime TestAnchorDate { get; } = DateTime.UtcNow.Date;

	public static DateTime GetUtcTime(DateTime date, int daysOffset, int hour, int minute, int second = 0)
	{
		return DateTime.SpecifyKind(date.Date + new TimeSpan(daysOffset, hour, minute, second), DateTimeKind.Utc);
	}

	private static string? StepMessage(int index) => index >= 0 ? $"[step {index}]" : null;

	public static void AssertRecord(TimeValue expectedRecord, TimeValue actualRecord, int index = -1)
	{
		string? msg = StepMessage(index);
		if (expectedRecord.IsEmpty)
		{
			Assert.IsTrue(actualRecord.IsEmpty, msg);
		}
		else
		{
			Assert.IsFalse(actualRecord.IsEmpty, msg);
			Assert.AreEqual(expectedRecord.Time, actualRecord.Time, msg);
			Assert.AreEqual(expectedRecord.Value, actualRecord.Value, msg);
			Assert.AreEqual(expectedRecord.Flags & ~TimeValueFlags.Local, actualRecord.Flags, msg);
		}
	}

	public static void AssertRecordWithMinMax(TimeValue expectedRecord, TimeValue actualRecord, int index = -1)
	{
		string? msg = StepMessage(index);
		if (expectedRecord.IsEmpty)
		{
			Assert.IsTrue(actualRecord.IsEmpty, msg);
		}
		else
		{
			Assert.IsFalse(actualRecord.IsEmpty, msg);
			Assert.AreEqual(expectedRecord.Time, actualRecord.Time, msg);
			Assert.AreEqual(expectedRecord.Value, actualRecord.Value, msg);
			Assert.AreEqual(expectedRecord.MinValue, actualRecord.MinValue, msg);
			Assert.AreEqual(expectedRecord.MaxValue, actualRecord.MaxValue, msg);
			Assert.AreEqual(expectedRecord.Flags & ~TimeValueFlags.Local, actualRecord.Flags, msg);
		}
	}

	public static void AssertRecordNoTime(TimeValue expectedRecord, TimeValue actualRecord, int index = -1)
	{
		string? msg = StepMessage(index);
		if (expectedRecord.IsEmpty)
		{
			Assert.IsTrue(actualRecord.IsEmpty, msg);
		}
		else
		{
			Assert.IsFalse(actualRecord.IsEmpty, msg);
			Assert.AreEqual(expectedRecord.Value, actualRecord.Value, msg);
			Assert.AreEqual(expectedRecord.Flags & ~TimeValueFlags.Local, actualRecord.Flags, msg);
		}
	}

	public static void AssertRecordWithMinMaxNoTime(TimeValue expectedRecord, TimeValue actualRecord, int index = -1)
	{
		string? msg = StepMessage(index);
		if (expectedRecord.IsEmpty)
		{
			Assert.IsTrue(actualRecord.IsEmpty, msg);
		}
		else
		{
			Assert.IsFalse(actualRecord.IsEmpty, msg);
			Assert.AreEqual(expectedRecord.Value, actualRecord.Value, msg);
			Assert.AreEqual(expectedRecord.MinValue, actualRecord.MinValue, msg);
			Assert.AreEqual(expectedRecord.MaxValue, actualRecord.MaxValue, msg);
			Assert.AreEqual(expectedRecord.Flags & ~TimeValueFlags.Local, actualRecord.Flags, msg);
		}
	}

	public static void AssertRecords(IEnumerable<TimeValue> expectedRecords, IEnumerable<TimeValue> actualRecords)
	{
		var expectedEnumerator = expectedRecords.GetEnumerator();
		var actualEnumerator = actualRecords.GetEnumerator();
		int index = 0;
		while (true)
		{
			bool expectedContinue = expectedEnumerator.MoveNext();
			bool actualContinue = actualEnumerator.MoveNext();
			if (expectedContinue != actualContinue)
				Assert.Fail("The sequences have different length. " + (expectedContinue ? "Expected more elements." : "More elements than expected."));
			if (!expectedContinue)
				break;
			AssertRecord(expectedEnumerator.Current, actualEnumerator.Current, index);
			index++;
		}
	}

	public static void AssertRecordsWithMinMax(IEnumerable<TimeValue> expectedRecords, IEnumerable<TimeValue> actualRecords)
	{
		var expectedEnumerator = expectedRecords.GetEnumerator();
		var actualEnumerator = actualRecords.GetEnumerator();
		int index = 0;
		while (true)
		{
			bool expectedContinue = expectedEnumerator.MoveNext();
			bool actualContinue = actualEnumerator.MoveNext();
			if (expectedContinue != actualContinue)
				Assert.Fail("The sequences have different length. " + (expectedContinue ? "Expected more elements." : "More elements than expected."));
			if (!expectedContinue)
				break;
			AssertRecordWithMinMax(expectedEnumerator.Current, actualEnumerator.Current, index);
			index++;
		}
	}

	public static void AssertRecordsNoTime(IEnumerable<TimeValue> expectedRecords, IEnumerable<TimeValue> actualRecords)
	{
		var expectedEnumerator = expectedRecords.GetEnumerator();
		var actualEnumerator = actualRecords.GetEnumerator();
		int index = 0;
		while (true)
		{
			bool expectedContinue = expectedEnumerator.MoveNext();
			bool actualContinue = actualEnumerator.MoveNext();
			if (expectedContinue != actualContinue)
				Assert.Fail("The sequences have different length. " + (expectedContinue ? "Expected more elements." : "More elements than expected."));
			if (!expectedContinue)
				break;
			AssertRecordNoTime(expectedEnumerator.Current, actualEnumerator.Current, index);
			index++;
		}
	}

	public static void AssertRecordsWithMinMaxNoTime(IEnumerable<TimeValue> expectedRecords, IEnumerable<TimeValue> actualRecords)
	{
		var expectedEnumerator = expectedRecords.GetEnumerator();
		var actualEnumerator = actualRecords.GetEnumerator();
		int index = 0;
		while (true)
		{
			bool expectedContinue = expectedEnumerator.MoveNext();
			bool actualContinue = actualEnumerator.MoveNext();
			if (expectedContinue != actualContinue)
				Assert.Fail("The sequences have different length. " + (expectedContinue ? "Expected more elements." : "More elements than expected."));
			if (!expectedContinue)
				break;
			AssertRecordWithMinMaxNoTime(expectedEnumerator.Current, actualEnumerator.Current, index);
			index++;
		}
	}
}

/// <summary>
/// Owns a temporary directory plus a <see cref="FlexibleTimeSeries"/> source and a
/// <see cref="FixedTimeSeries"/> destination configured the way aggregator tests need them.
/// Provides a <see cref="Step"/> helper for loop-style temporal-accumulation tests where each
/// iteration adds one record and verifies state. Failures are collected and reported once at the
/// end, so a single broken expectation does not hide later regressions. The step index is included
/// in every failure message.
/// </summary>
internal sealed class SeriesFixture : IDisposable
{
	private readonly List<string> stepFailures = new();
	private bool disposed;
	private bool capturing;

	public TempDirectory TempDir { get; }
	public DateTime Anchor { get; }
	public TimeSeriesConfig SourceConfig { get; }
	public TimeSeriesConfig DestConfig { get; }
	public FlexibleTimeSeries Source { get; }
	public FixedTimeSeries Dest { get; }

	/// <summary>Index of the step currently executing inside <see cref="Step"/>. -1 outside of a step.</summary>
	public int CurrentStepIndex { get; private set; } = -1;

	public object? LastEventSender { get; private set; }
	public TimeValue LastAddedRecord { get; private set; }

	public SeriesFixture(TimeSeriesConfig? sourceConfig = null, TimeSeriesConfig? destConfig = null, DateTime? anchor = null)
	{
		Anchor = anchor ?? TestHelper.TestAnchorDate;
		SourceConfig = sourceConfig ?? DefaultHourlySourceConfig();
		DestConfig = destConfig ?? DefaultHourlyDestConfigWithMinMax();
		TempDir = new TempDirectory();
		Source = new FlexibleTimeSeries(TempDir.FullName, "src_", SourceConfig);
		Dest = new FixedTimeSeries(TempDir.FullName, DestConfig.Interval.ToString(), DestConfig);
	}

	/// <summary>Hourly source config matching the most common aggregator-test setup.</summary>
	public static TimeSeriesConfig DefaultHourlySourceConfig() => new()
	{
		StorageType = TimeSeriesStorageType.Float64,
		Interval = Duration.Parse("PT1H"),
		Length = Duration.Parse("P1D")
	};

	/// <summary>Hourly destination config without min/max.</summary>
	public static TimeSeriesConfig DefaultHourlyDestConfig() => new()
	{
		StorageType = TimeSeriesStorageType.Float64,
		Interval = Duration.Parse("PT1H"),
		Length = Duration.Parse("P1D")
	};

	/// <summary>Hourly destination config with min/max.</summary>
	public static TimeSeriesConfig DefaultHourlyDestConfigWithMinMax() => new()
	{
		StorageType = TimeSeriesStorageType.Float64,
		Interval = Duration.Parse("PT1H"),
		Length = Duration.Parse("P1D"),
		HasMinMaxValues = true
	};

	/// <summary>
	/// Start capturing <see cref="FixedTimeSeries.RecordAdded"/> events on <see cref="Dest"/>.
	/// Call this AFTER <c>aggregator.Initialize()</c> so initialization-time replays do not pollute
	/// <see cref="LastAddedRecord"/> / <see cref="LastEventSender"/>.
	/// </summary>
	public void CaptureDestEvents()
	{
		if (!capturing)
		{
			Dest.RecordAdded += OnRecordAdded;
			capturing = true;
		}
	}

	private void OnRecordAdded(object? sender, TimeValue record)
	{
		LastEventSender = sender;
		LastAddedRecord = record;
	}

	public DateTime At(int daysOffset, int hour, int minute, int second = 0)
		=> TestHelper.GetUtcTime(Anchor, daysOffset, hour, minute, second);

	public TimeValue GetDestAt(int daysOffset, int hour, int minute, int second = 0)
		=> Dest.Get(At(daysOffset, hour, minute, second));

	/// <summary>
	/// Adds a source record (via <see cref="FlexibleTimeSeries.AddOrUpdate"/>) then runs a block of
	/// asserts. Any exception thrown by the block is captured, tagged with the step index, and
	/// stored; execution continues with subsequent steps. Call <see cref="AssertAllStepsPassed"/>
	/// at the end of the loop to surface collected failures.
	/// </summary>
	public void Step(int index, TimeValue addRecord, Action<SeriesFixture> assert)
	{
		Source.AddOrUpdate(addRecord);
		RunStep(index, assert);
	}

	/// <summary>
	/// Like <see cref="Step"/> but does not add a record. Use for verifying state after an
	/// operation other than <c>AddOrUpdate</c> (e.g. <c>FinishInterval</c>).
	/// </summary>
	public void StepNoAdd(int index, Action<SeriesFixture> assert)
	{
		RunStep(index, assert);
	}

	private void RunStep(int index, Action<SeriesFixture> assert)
	{
		CurrentStepIndex = index;
		try
		{
			assert(this);
		}
		catch (Exception ex)
		{
			stepFailures.Add($"[step {index}] {ex.Message}");
		}
		finally
		{
			CurrentStepIndex = -1;
		}
	}

	/// <summary>Throw if any step recorded a failure. Call once at the end of a loop-style test.</summary>
	public void AssertAllStepsPassed()
	{
		if (stepFailures.Count > 0)
		{
			Assert.Fail($"{stepFailures.Count} step assertion(s) failed:{Environment.NewLine}{string.Join(Environment.NewLine, stepFailures)}");
		}
	}

	public void AssertDestAt(int daysOffset, int hour, int minute, TimeValue expected)
		=> TestHelper.AssertRecordNoTime(expected, GetDestAt(daysOffset, hour, minute), CurrentStepIndex);

	public void AssertDestAtWithMinMax(int daysOffset, int hour, int minute, TimeValue expected)
		=> TestHelper.AssertRecordWithMinMaxNoTime(expected, GetDestAt(daysOffset, hour, minute), CurrentStepIndex);

	public void AssertDestEmptyAt(int daysOffset, int hour, int minute)
	{
		TimeValue actual = GetDestAt(daysOffset, hour, minute);
		Assert.IsTrue(
			actual.IsEmpty,
			$"[step {CurrentStepIndex}] expected empty dest at +{daysOffset}d {hour:00}:{minute:00}, got value={actual.Value} flags={actual.Flags}");
	}

	public void AssertDestMissingAt(int daysOffset, int hour, int minute)
	{
		TimeValue actual = GetDestAt(daysOffset, hour, minute);
		Assert.IsTrue(
			actual.IsMissing,
			$"[step {CurrentStepIndex}] expected missing dest at +{daysOffset}d {hour:00}:{minute:00}, got value={actual.Value} flags={actual.Flags}");
	}

	/// <summary>
	/// Debug helper: write the current dest contents at every hourly slot in the range as readable
	/// C# expectation literals to the console. Intended for fixing expectations on a failing test.
	/// Call once, copy the output into the test, then remove the call.
	/// </summary>
	public void DumpDestExpectations(int daysOffset, int hourStart, int hourEndInclusive)
	{
		for (int h = hourStart; h <= hourEndInclusive; h++)
		{
			TimeValue v = GetDestAt(daysOffset, h, 0);
			string label = $"{(daysOffset >= 0 ? "+" : "")}{daysOffset}d {h:00}:00";
			if (v.IsEmpty)
			{
				Console.WriteLine($"// {label}: empty");
			}
			else
			{
				Console.WriteLine($"// {label}: value={v.Value} min={v.MinValue} max={v.MaxValue} flags={v.Flags}");
			}
		}
	}

	public void Dispose()
	{
		if (disposed)
			return;
		disposed = true;
		if (capturing)
		{
			Dest.RecordAdded -= OnRecordAdded;
		}
		Dest.Dispose();
		Source.Dispose();
		TempDir.Dispose();
	}
}
