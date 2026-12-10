using System.Globalization;
using Unclassified.TimeData.Storage;

namespace Unclassified.TimeData.UnitTests.TestSupport;

/// <summary>
/// Owns a temporary directory plus the source and destination series a calculation test needs, and
/// records the records emitted through a captured destination so both persisted records and the
/// non-persisted (<see cref="ProcessingFlags.DoNotPersist"/>) live running values and their
/// revocations can be observed.
/// </summary>
/// <remarks>
/// <para>
/// Use <see cref="Flexible"/> for flexible series (arbitrary record times) and <see cref="Fixed"/>
/// for fixed-grid series (used by the destination-compatibility validation tests). All series and
/// the temporary directory are disposed by <see cref="Dispose"/>.
/// </para>
/// <para>
/// Call <see cref="Capture"/> on the destination to start collecting into <see cref="Emitted"/>.
/// Capture before <c>Initialize</c> when the test needs the start-up emissions; capture after
/// <c>Initialize</c> to ignore them, mirroring <see cref="SeriesFixture.CaptureDestEvents"/>.
/// Persisted state is read back with <see cref="Get"/> / the series' own read methods; a running
/// value is in <see cref="Emitted"/> but not persisted, and a revocation is an emitted
/// <see cref="TimeValue.IsEmpty"/> record.
/// </para>
/// </remarks>
internal sealed class CalculationFixture : IDisposable
{
	private readonly List<IDisposable> disposables = [];
	private TimeSeries? capturedDestination;

	/// <summary>
	/// Gets the temporary directory holding the series files. Deleted on <see cref="Dispose"/>.
	/// </summary>
	public TempDirectory TempDir { get; } = new();

	/// <summary>
	/// Gets the time anchor that relative time strings passed to <see cref="At"/> are added to.
	/// </summary>
	public DateTime Anchor { get; } = TestHelper.TestAnchorDate;

	/// <summary>
	/// Gets the clock of the series that <see cref="Flexible"/> creates, which stands still at
	/// <see cref="TestHelper.TestClockOffset"/> after <see cref="Anchor"/>.
	/// </summary>
	public TimeProvider Clock { get; } =
		new FixedTimeProvider(TestHelper.TestAnchorDate + TestHelper.TestClockOffset);

	/// <summary>
	/// Gets the records emitted through the captured destination (both persisted and
	/// non-persisted), in order. See <see cref="Capture"/>.
	/// </summary>
	public List<TimeValue> Emitted { get; } = [];

	/// <summary>
	/// Converts a time string like "6:00" or "6:00:00.200" to a UTC <see cref="DateTime"/> by
	/// adding the corresponding <see cref="TimeSpan"/> to <see cref="Anchor"/>.
	/// </summary>
	public DateTime At(string timeStr)
	{
		if (TimeSpan.TryParse(timeStr, CultureInfo.InvariantCulture, out var timeSpan))
			return DateTime.SpecifyKind(Anchor + timeSpan, DateTimeKind.Utc);
		throw new ArgumentException($"Invalid time format: {timeStr}. Expected standard TimeSpan format.");
	}

	/// <summary>
	/// Creates a flexible time series in the temporary directory.
	/// </summary>
	/// <param name="fileNamePrefix">The file name prefix, unique per series within the test.</param>
	/// <param name="length">The retention length. Defaults to seven days.</param>
	public FileFlexibleTimeSeries Flexible(string fileNamePrefix, Duration? length = null)
	{
		var config = new TimeSeriesConfig
		{
			StorageType = TimeSeriesStorageType.Float64,
			Interval = Duration.Parse("P1D"),
			Length = length ?? Duration.Parse("P7D"),
		};
		var series = new FileFlexibleTimeSeries(TempDir.FullName, fileNamePrefix, config, timeProvider: Clock);
		disposables.Add(series);
		return series;
	}

	/// <summary>
	/// Creates an in-memory fixed-grid time series with the given interval. Used by the
	/// destination-compatibility validation tests, which only inspect the config.
	/// </summary>
	/// <param name="name">The series name.</param>
	/// <param name="interval">The fixed grid interval.</param>
	/// <param name="length">The retention length. Defaults to 7 days.</param>
	public MemoryFixedTimeSeries Fixed(string name, Duration interval, Duration? length = null)
	{
		var config = new TimeSeriesConfig
		{
			StorageType = TimeSeriesStorageType.Float64,
			Interval = interval,
			Length = length ?? Duration.Parse("P7D"),
		};
		var series = new MemoryFixedTimeSeries(name, config);
		disposables.Add(series);
		return series;
	}

	/// <summary>
	/// Starts recording the records raised by <paramref name="destination"/> into
	/// <see cref="Emitted"/>.
	/// </summary>
	public void Capture(TimeSeries destination)
	{
		capturedDestination = destination;
		destination.RecordAdded += OnRecordAdded;
	}

	private void OnRecordAdded(object? sender, TimeValue record) => Emitted.Add(record);

	/// <summary>
	/// Gets the persisted record at the given relative time from a series, or
	/// <see cref="TimeValue.Empty"/> if none.
	/// </summary>
	public TimeValue Get(TimeSeries series, string timeStr) => series.Get(At(timeStr));

	public void Dispose()
	{
		if (capturedDestination != null)
			capturedDestination.RecordAdded -= OnRecordAdded;
		foreach (var disposable in disposables)
		{
			disposable.Dispose();
		}
		TempDir.Dispose();
	}
}
