using System.Globalization;
using System.Runtime.InteropServices;
using Unclassified.TimeData.Storage;

namespace Unclassified.TimeData.UnitTests.TestSupport;

/// <summary>
/// Owns a temporary directory plus a <see cref="FileFlexibleTimeSeries"/> source and a
/// <see cref="FixedTimeSeries"/> destination configured the way aggregator tests need them.
/// Provides a <see cref="Step"/> helper for loop-style temporal-accumulation tests where each
/// iteration adds one record and verifies state. Failures are collected and reported once at the
/// end, so a single broken expectation does not hide later regressions. The step index is included
/// in every failure message.
/// </summary>
internal sealed class SeriesFixture : IDisposable
{
	private readonly List<string> stepFailures = [];
	private bool disposed;
	private bool capturing;
	private bool stepUsed;

	/// <summary>
	/// Gets the temporary directory that holds the source and destination series files used for the
	/// test. Deleted on <see cref="Dispose"/>.
	/// </summary>
	public TempDirectory TempDir { get; }

	/// <summary>
	/// Gets the time anchor that relative time strings passed to <see cref="At"/> are added to.
	/// </summary>
	public DateTime Anchor { get; }

	/// <summary>
	/// Gets the clock of the <see cref="Source"/> series, which an aggregator under test also uses
	/// when its <see cref="Aggregations.Aggregator.Initialize"/> replays existing source records.
	/// </summary>
	public TimeProvider Clock { get; }

	/// <summary>
	/// Gets the configuration of the <see cref="Source"/> series.
	/// </summary>
	public TimeSeriesConfig SourceConfig { get; }

	/// <summary>
	/// Gets the configuration of the <see cref="Dest"/> series.
	/// </summary>
	public TimeSeriesConfig DestConfig { get; }

	/// <summary>
	/// Gets the source series that records are added to (e.g. via <see cref="Step"/> or
	/// <see cref="AddSourceRecord"/>).
	/// </summary>
	public FileFlexibleTimeSeries Source { get; }

	/// <summary>
	/// Gets the destination series that the aggregator under test writes its aggregated records to.
	/// </summary>
	public FixedTimeSeries Dest { get; }

	/// <summary>
	/// Gets the index of the step currently executing inside <see cref="Step"/>. -1 outside of a
	/// step.
	/// </summary>
	public int CurrentStepIndex { get; private set; } = -1;

	/// <summary>
	/// Gets the sender of the last <see cref="FixedTimeSeries.RecordAdded"/> event captured on
	/// <see cref="Dest"/>, or <see langword="null"/> if none was captured.
	/// See <see cref="CaptureDestEvents"/>.
	/// </summary>
	public object? LastEventSender { get; private set; }

	/// <summary>
	/// Gets the record of the last <see cref="FixedTimeSeries.RecordAdded"/> event captured on
	/// <see cref="Dest"/>. See <see cref="CaptureDestEvents"/>.
	/// </summary>
	public TimeValue LastAddedRecord { get; private set; }

	/// <summary>
	/// Initializes a new instance of the <see cref="SeriesFixture"/> class, creating a temporary
	/// directory with a source and a destination series.
	/// </summary>
	/// <param name="sourceConfig">The configuration for the source series. Defaults to
	///   <see cref="DefaultHourlySourceConfig"/> if unset.</param>
	/// <param name="destConfig">The configuration for the destination series. Defaults to
	///   <see cref="DefaultHourlyDestConfigWithMinMax"/> if unset.</param>
	/// <param name="anchor">The anchor date for relative time calculations. Defaults to
	///   <see cref="TestHelper.TestAnchorDate"/> if unset.</param>
	/// <param name="sourceFactory">An optional factory to create the source series, called with the
	///   temporary directory, the file name prefix, the source config and the clock. Use it to inject
	///   a derived source (e.g. a counting/spying one). Defaults to a plain
	///   <see cref="FileFlexibleTimeSeries"/>.</param>
	/// <param name="clock">The clock of the source series. Defaults to a clock that stands still at
	///   <see cref="TestHelper.TestClockOffset"/> after the anchor if unset.</param>
	public SeriesFixture(
		TimeSeriesConfig? sourceConfig = null,
		TimeSeriesConfig? destConfig = null,
		DateTime? anchor = null,
		Func<string, string, TimeSeriesConfig, TimeProvider, FileFlexibleTimeSeries>? sourceFactory = null,
		TimeProvider? clock = null)
	{
		Anchor = anchor ?? TestHelper.TestAnchorDate;
		Clock = clock ?? new FixedTimeProvider(Anchor + TestHelper.TestClockOffset);
		SourceConfig = sourceConfig ?? DefaultHourlySourceConfig();
		DestConfig = destConfig ?? DefaultHourlyDestConfigWithMinMax();
		TempDir = new TempDirectory();
		Source = sourceFactory is not null ?
			sourceFactory(TempDir.FullName, "src_", SourceConfig, Clock) :
			new FileFlexibleTimeSeries(TempDir.FullName, "src_", SourceConfig, timeProvider: Clock);
		Dest = new FileFixedTimeSeries(TempDir.FullName, DestConfig.Interval.ToString(), DestConfig);
	}

	/// <summary>
	/// Hourly source config without min/max matching the most common aggregator-test setup.
	/// </summary>
	public static TimeSeriesConfig DefaultHourlySourceConfig() => new()
	{
		StorageType = TimeSeriesStorageType.Float64,
		Interval = Duration.Parse("PT1H"),
		Length = Duration.Parse("P1D")
	};

	/// <summary>
	/// Hourly source config with min/max, for aggregating a source that carries a value range per
	/// record.
	/// </summary>
	public static TimeSeriesConfig DefaultHourlySourceConfigWithMinMax() => new()
	{
		StorageType = TimeSeriesStorageType.Float64,
		Interval = Duration.Parse("PT1H"),
		Length = Duration.Parse("P1D"),
		HasMinMaxValues = true
	};

	/// <summary>
	/// Hourly destination config without min/max.
	/// </summary>
	public static TimeSeriesConfig DefaultHourlyDestConfig() => new()
	{
		StorageType = TimeSeriesStorageType.Float64,
		Interval = Duration.Parse("PT1H"),
		Length = Duration.Parse("P1D")
	};

	/// <summary>
	/// Hourly destination config with min/max.
	/// </summary>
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

	/// <summary>
	/// Converts a time string like "1:00" or "2.05:00" to a DateTime by adding the corresponding
	/// TimeSpan to the Anchor. The format is the standard TimeSpan format.
	/// </summary>
	public DateTime At(string timeStr)
	{
		if (TimeSpan.TryParse(timeStr, CultureInfo.InvariantCulture, out var timeSpan))
			return DateTime.SpecifyKind(Anchor + timeSpan, DateTimeKind.Utc);
		throw new ArgumentException($"Invalid time format: {timeStr}. Expected standard TimeSpan format.");
	}

	/// <summary>
	/// Gets the record from <see cref="Dest"/> at the time corresponding to the given time string
	/// (via <see cref="At"/>).
	/// </summary>
	public TimeValue GetDestAt(string timeStr)
		=> Dest.Get(At(timeStr));

	/// <summary>
	/// Adds a source record at the time corresponding to the given time string (via
	/// <see cref="At"/>), value and flags.
	/// </summary>
	public void AddSourceRecord(string addTime, double value, TimeValueFlags flags = default)
	{
		Source.AddOrUpdate(new TimeValue(At(addTime), value, flags));
	}

	public void Step(int index, string addTime, double addValue, Action<SeriesFixture> assert) =>
		Step(index, addTime, addValue, default, assert);

	/// <summary>
	/// Adds a source record (via <see cref="FileFlexibleTimeSeries.AddOrUpdate"/>) then runs a block of
	/// asserts. Any exception thrown by the block is captured, tagged with the step index, and
	/// stored; execution continues with subsequent steps. Call <see cref="AssertAllStepsPassed"/>
	/// at the end of the loop to surface collected failures.
	/// </summary>
	public void Step(int index, string addTime, double addValue, TimeValueFlags addFlags, Action<SeriesFixture> assert)
	{
		Source.AddOrUpdate(new TimeValue(At(addTime), addValue, addFlags));
		RunStep(index, assert);
	}

	public void Step(int index, string addTime, double addValue, double addMinValue, double addMaxValue, Action<SeriesFixture> assert) =>
		Step(index, addTime, addValue, addMinValue, addMaxValue, default, assert);

	/// <summary>
	/// Like <see cref="Step(int, string, double, TimeValueFlags, Action{SeriesFixture})"/> but adds
	/// a source record that carries a min/max value range. Requires a source config with
	/// <see cref="TimeSeriesConfig.HasMinMaxValues"/> set (see
	/// <see cref="DefaultHourlySourceConfigWithMinMax"/>).
	/// </summary>
	public void Step(int index, string addTime, double addValue, double addMinValue, double addMaxValue, TimeValueFlags addFlags, Action<SeriesFixture> assert)
	{
		Source.AddOrUpdate(new TimeValue(At(addTime), addValue, addMinValue, addMaxValue, addFlags));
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
		stepUsed = true;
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

	/// <summary>
	/// Throws if any step recorded a failure. Call once at the end of a loop-style test.
	/// </summary>
	public void AssertAllStepsPassed()
	{
		// Clear the flag first so that even if the assertion below fails, Dispose does not also
		// complain about a missing AssertAllStepsPassed call.
		stepUsed = false;
		if (stepFailures.Count > 0)
		{
			Assert.Fail($"{stepFailures.Count} step assertion(s) failed:{Environment.NewLine}{string.Join(Environment.NewLine, stepFailures)}");
		}
	}

	/// <summary>
	/// Asserts that the record in <see cref="Dest"/> at the given time has the expected value and
	/// flags. The time of <paramref name="expected"/> is not compared, but only used to fetch the
	/// record from <see cref="Dest"/>.
	/// </summary>
	public void AssertDestAt(string timeStr, double value, TimeValueFlags flags = default)
		=> TestHelper.AssertRecordNoTime(new TimeValue(value, flags), GetDestAt(timeStr), CurrentStepIndex);

	/// <summary>
	/// Asserts that the record in <see cref="Dest"/> at the given time has the expected value, min
	/// and max values, and flags. The time of <paramref name="expected"/> is not compared, but only
	/// used to fetch the record from <see cref="Dest"/>.
	/// </summary>
	public void AssertDestAtWithMinMax(string timeStr, double value, double minValue, double maxValue, TimeValueFlags flags = default)
		=> TestHelper.AssertRecordWithMinMaxNoTime(new TimeValue(value, minValue, maxValue, flags), GetDestAt(timeStr), CurrentStepIndex);

	/// <summary>
	/// Asserts that the record in <see cref="Dest"/> at the given time is empty.
	/// </summary>
	public void AssertDestEmptyAt(string timeStr)
	{
		TimeValue actual = GetDestAt(timeStr);
		Assert.IsTrue(
			actual.IsEmpty,
			$"[step {CurrentStepIndex}] expected empty dest at {timeStr}, got value={actual.Value} flags={actual.Flags}");
	}

	/// <summary>
	/// Asserts that the record in <see cref="Dest"/> at the given time has the
	/// <see cref="TimeValueFlags.Missing"/> flag.
	/// </summary>
	public void AssertDestMissingAt(string timeStr)
	{
		TimeValue actual = GetDestAt(timeStr);
		Assert.IsTrue(
			actual.IsMissing,
			$"[step {CurrentStepIndex}] expected missing dest at {timeStr}, got value={actual.Value} flags={actual.Flags}");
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
			string timeStr = daysOffset == 0 ? $"{h}:00" : $"{daysOffset}.{h:00}:00";
			TimeValue v = GetDestAt(timeStr);
			string label = $"{(daysOffset >= 0 ? "+" : "")}{daysOffset}d {h:00}:00";
			if (v.IsEmpty)
				Console.WriteLine($"// {label}: empty");
			else
				Console.WriteLine($"// {label}: value={v.Value} min={v.MinValue} max={v.MaxValue} flags={v.Flags}");
		}
	}

	/// <summary>
	/// Disposes the destination and source series and the temporary directory. If <see cref="Step"/>
	/// (or <see cref="StepNoAdd"/>) was used but <see cref="AssertAllStepsPassed"/> was never called,
	/// throws to surface the otherwise silently swallowed step failures, unless an exception is
	/// already propagating out of the test.
	/// </summary>
	public void Dispose()
	{
		if (disposed)
			return;
		disposed = true;
		if (capturing)
			Dest.RecordAdded -= OnRecordAdded;
		Dest.Dispose();
		Source.Dispose();
		TempDir.Dispose();

		// Guard against the easy-to-make mistake of using Step (or StepNoAdd) without ever calling
		// AssertAllStepsPassed. Without that final call, any collected step failures are silently
		// swallowed and the test passes even though assertions failed. Fail loudly instead so the
		// missing call gets added. Only do this when no exception is already propagating out of the
		// using block (GetExceptionPointers is non-zero in that case), so a genuine test failure is
		// never masked by this diagnostic.
		if (stepUsed && Marshal.GetExceptionPointers() == IntPtr.Zero)
		{
			throw new InvalidOperationException("SeriesFixture.Step was used but AssertAllStepsPassed was never called, so any collected step failures would be silently swallowed. Add a call to AssertAllStepsPassed() at the end of the test (inside the 'using' block).");
		}
	}
}
