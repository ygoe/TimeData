# Unclassified.TimeData

A .NET library that stores numeric time-series data in its own compact binary file format and derives aggregations and calculations from it, built for small hosts such as a Raspberry Pi.

- **Compact files** with fixed record lengths and selectable number formats, down to 2 bytes per record.
- **Few write operations**, to spare the SD card of a small computer: records are written in place or appended, and nothing is rewritten unless the host asks for it.
- **Aggregations** that keep coarser series up to date while data arrives: averages, minimum, maximum, first, last, sum, count, difference, duration and change counts per interval, and moving (sliding-window) statistics.
- **Calculations** that combine several series with a rule of the host, either into a new value series or into the duration that a condition stays true.
- **Quality flags** on every record (ratings, missing, implausible, incomplete, provisional) that the aggregations and calculations pass on to their results.
- No dependencies besides .NET and `Microsoft.Extensions.Logging.Abstractions`, compatible with Native AOT and trimming. Targets .NET 9 and .NET 10.

The library contains no server, database or user interface. A host application creates the series, writes the data it acquires, wires up the aggregations and calculations, and drives them with its timer.

## Concepts

### Records

A record is a `TimeValue`: a time, a value, an optional minimum and maximum value, and `TimeValueFlags`. Times have millisecond resolution. A time with `DateTimeKind.Utc` is taken as UTC, any other time as local time in the time zone configured for the series; the read methods always return UTC times.

The flags hold one rating (`Unrated`, `Good`, `Warning`, `Error` or `Missing`) and the marks `Implausible`, `Incomplete` and `Provisional`. Write a `Missing` record when a value could not be read instead of leaving it out, so that the derived series show the gap: an aggregation over missing data is marked `Incomplete`, or `Missing` if no valid value covers its interval. A result whose interval is not finished yet is marked `Provisional`.

A record is deleted by writing an empty record for its time, `TimeValue.EmptyFor(time)`. The read methods never return empty records, except `Get` when no record exists at that time. Note that `default(TimeValue)` is not empty; use `TimeValue.Empty` and `IsEmpty`.

### Durations

Intervals and lengths are `Duration` values in the ISO 8601 format, which keep months apart from shorter units because months differ in length: `Duration.Parse("PT15S")`, `"PT5M"`, `"PT1H"`, `"P1D"`, `"P1M"`, `"P1Y"`. Time grids are aligned to multiples of the interval counted from `DateTime.MinValue`, so `PT5M` slots start at full 5 minutes, `P1D` slots at midnight, `P7D` slots on Mondays and `P3M` slots at calendar quarters.

### Time series

All series derive from `TimeSeries` and share the same read and write methods. There are two kinds, each with a file and an in-memory implementation:

| | File | In memory |
|-|-|-|
| **Fixed**: one record per slot of an aligned grid | `FileFixedTimeSeries` | `MemoryFixedTimeSeries` |
| **Flexible**: records at arbitrary times | `FileFlexibleTimeSeries` | `MemoryFlexibleTimeSeries` |

A **fixed series** is a ring buffer of `Length / Interval` slots in a single file `{prefix}.db`. A record's time determines its slot, so the file never grows (once it has reached its full length) and a write changes only a few bytes. A record later than the latest one moves the window forward and drops the oldest records. This is the type for aggregated data: every aggregator writes into a fixed series.

A **flexible series** keeps one file per `Interval` (e.g. one file per day, `{prefix}2026-11-28.db`) and is the type for raw data that arrives at irregular times. Records are appended; an update or deletion of an older record is appended as well and makes the file grow until `Optimize` rewrites it. Reading from optimised files uses efficient binary searching, as long as no unsorted record is added. `PurgeFiles` deletes the files older than `Length`, except the one with the latest record.

The in-memory series behave the same way through the `TimeSeries` members but start empty on every run. They are useful for intermediate results that need not survive a restart, and for tests.

The `TimeSeriesConfig` sets the storage format:

| Property | Meaning |
|-|-|
| `StorageType` | `Int8`, `Int16`, `Int32`, `Float16`, `Float32` or `Float64` (default). Integer types store `round(value * StorageFactor)`, clamped to their range. |
| `StorageFactor` | E.g. 10 to keep one decimal place in an integer type. |
| `Interval` | Fixed series: the record interval. Flexible series: the time covered by one file (at most 49 days, or one month plus up to 18 days). |
| `Length` | How far back the series keeps data, in calendar time. A fixed series can combine a length in months with an interval in days or hours, or the other way around; its file then has room for the longest months (31 days per month of the length, 28 days per month of the interval). |
| `HasMinMaxValues` | Also store a minimum and maximum per record, e.g. for averages. Triples the value size. |
| `TimeZone` | The time zone of non-UTC times, by default the local one. Not stored in the file. |

An existing file keeps the storage format it was created with. A fixed series also rejects an existing file with a different interval, and a different length unless `allowRecreate` is set, which copies the records into a file of the new length.

## Getting started

```csharp
using Unclassified.TimeData;
using Unclassified.TimeData.Aggregations;
using Unclassified.TimeData.Storage;

// Raw temperature readings, one file per day, kept for 30 days
var raw = new FileFlexibleTimeSeries(dataDir, "temp-raw-", new TimeSeriesConfig
{
    StorageType = TimeSeriesStorageType.Int16,
    StorageFactor = 10,
    Interval = Duration.Parse("P1D"),
    Length = Duration.Parse("P30D")
});

// 5-minute and hourly averages with their min/max range, kept for about a year
var averageConfig = new TimeSeriesConfig
{
    StorageType = TimeSeriesStorageType.Int16,
    StorageFactor = 10,
    HasMinMaxValues = true,
    Length = Duration.Parse("P366D")
};
var avg5m = new FileFixedTimeSeries(dataDir, "temp-avg-5m",
    new TimeSeriesConfig(averageConfig) { Interval = Duration.Parse("PT5M") });
var avg1h = new FileFixedTimeSeries(dataDir, "temp-avg-1h",
    new TimeSeriesConfig(averageConfig) { Interval = Duration.Parse("PT1H") });

// Each level reads the next finer one
var avg5mAggregator = new AverageAggregator(raw, avg5m) { IsRawSourceAggregator = true };
var avg1hAggregator = new AverageAggregator(avg5m, avg1h) { RawSourceAggregator = avg5mAggregator };
avg5mAggregator.Initialize();
avg1hAggregator.Initialize();
```

`Initialize` subscribes the aggregator to its source. If the destination is still empty, it first aggregates the source data that already exists, as far back as the destination's length. Initialize the aggregators from the raw data upwards.

Then write the acquired data into the raw series. The aggregators update their destinations immediately:

```csharp
raw.AddOrUpdate(new TimeValue(DateTime.UtcNow, 21.4));
raw.AddOrUpdate(new TimeValue(DateTime.UtcNow, 0, TimeValueFlags.Missing));   // the sensor did not respond
raw.AddOrUpdate(TimeValue.EmptyFor(wrongTime));   // deletes the record at wrongTime
```

Read the data with `Get` (a record at exactly that time), `GetRange` (all records in a time range, including the end time), `GetLatest` and `GetFirst`:

```csharp
var current = raw.GetLatest(DateTime.MaxValue, 1).FirstOrDefault(TimeValue.Empty);
foreach (var record in avg1h.GetRange(DateTime.UtcNow.AddDays(-1), DateTime.UtcNow))
{
    Console.WriteLine($"{record.Time:u} {record.Value} ({record.MinValue} to {record.MaxValue}) {record.Flags}");
}
```

### The host's timer

The library has no timer of its own for the aggregation. The host calls a few methods regularly, e.g. every 15 seconds or shortly after each interval boundary:

```csharp
var now = DateTime.UtcNow;
avg5mAggregator.FinishInterval(now);   // finishes elapsed intervals, also without new data
avg1hAggregator.FinishInterval(now);
movingAggregator.Tick(now);            // for moving statistics
calculation.Tick(now);                 // for calculations
```

Without `FinishInterval`, an interval stays `Provisional` and the intervals after the last source record stay empty until the next record arrives. Records that arrive late for a finished interval still correct it.

Some maintenance is left to the host as well, because it causes write operations that only the host can schedule sensibly:

- `Flush()` on each file series writes the cached changes to the disk. Everything since the last flush is lost in a power failure, so call it as often as that is acceptable, e.g. every minute. `Dispose()` flushes too.
- `FileFlexibleTimeSeries.Optimize()` rewrites files that contain updates or deletions, e.g. once a day after midnight. Sorted files are also read faster.
- `FileFlexibleTimeSeries.PurgeFiles()` deletes the files beyond the configured length, e.g. once a day.
- `ReleaseUnusedCachePages()` frees cache pages that were not used since its last call. Each open file caches up to 16 pages of 4 KiB.

At shutdown, dispose the calculations and aggregators first and the series last.

## Downsampling and statistics

Both are built from aggregators, but they mean different things:

**Downsampling** reduces the time resolution without changing the meaning of the data. The 5-minute average of a temperature is still the temperature, just coarser, and a chart can pick the resolution that fits its time range instead of reading millions of raw values. Use `AverageAggregator` (with `HasMinMaxValues`, so that peaks are not lost), or `FirstAggregator` and `LastAggregator` for counter readings. Each level reads the next finer level, which keeps every level cheap. `DownsamplingSourceSelector` finds that level:

```csharp
var selector = new DownsamplingSourceSelector();
selector.AddSources([Duration.Parse("PT5M"), Duration.Parse("PT1H"), Duration.Parse("P1D")]);
selector.FindBestSourceFor(Duration.Parse("P1D"));   // PT1H
selector.FindBestSourceFor(Duration.Parse("PT5M"));  // Duration.Zero: use the raw series
```

**Statistics** compute a new quantity per interval, such as the energy consumed per hour from a meter reading. The result is a new metric and no substitute for the source. Compute statistics from the raw data, because an already aggregated source distorts them:

| Aggregator | Result per interval |
|-|-|
| `SumAggregator` | Sum of the values |
| `CountAggregator` | Number of records |
| `DifferenceAggregator` | Increase of a counter, e.g. consumption from a meter reading. `MaxPositiveChangeRate` and `MaxNegativeChangeRate` ignore implausible jumps such as counter resets; `NegateDifferences` turns a falling fill level into a consumption. |
| `DurationAggregator` | Seconds that the value was within the `ValueRanges`, e.g. how long a pump was on |
| `ChangesAggregator` | Number of value changes, e.g. how often a switch was operated |
| `MinimumAggregator`, `MaximumAggregator` | Lowest and highest value |

Average, minimum, maximum, first, last and duration carry the last value of an interval forward into the following intervals until a new record arrives, because a value is assumed to stay valid until it changes. Sum, count, difference and changes write nothing for an interval without records.

### Moving statistics

A moving aggregator computes a statistic over a trailing window, such as the average of the last 15 minutes, updated every minute. It reads a fixed series and writes into a fixed series of the same interval. Each record covers the window that *ends* at its time. A cheap in-memory series can provide the regular grid:

```csharp
var oneMinuteConfig = new TimeSeriesConfig { Interval = Duration.Parse("PT1M"), Length = Duration.Parse("PT1H") };
var avg1m = new MemoryFixedTimeSeries("temp-avg-1m", oneMinuteConfig);
var avg1mAggregator = new AverageAggregator(raw, avg1m);
var avg15mMoving = new FileFixedTimeSeries(dataDir, "temp-moving-15m",
    new TimeSeriesConfig { Interval = Duration.Parse("PT1M"), Length = Duration.Parse("P7D") });
var movingAggregator = new MovingAverageAggregator(avg1m, avg15mMoving, Duration.Parse("PT15M"));
avg1mAggregator.Initialize();
movingAggregator.Initialize();
```

`MovingAverageAggregator`, `MovingMinimumAggregator`, `MovingMaximumAggregator` and `MovingSumAggregator` are available. The change of a counter within the window is a `DifferenceAggregator` feeding a `MovingSumAggregator`.

## Calculations

A calculation combines the values of any number of source series with a rule of the host, a `CalculationInstruction`, e.g. implemented using an expression parser like from the `Unclassified.Expressions` library. The rule gets the target time and the value of each source as of that time (the latest record at or before it), and returns a number or `null` for "no result". The library never looks inside the rule, so it can be a formula interpreter, a lookup table or plain code.

For example, the dew point from the two series `temperature` and `humidity`:

```csharp
using Unclassified.TimeData.Calculations;

var dewPoint = new FileFlexibleTimeSeries(dataDir, "dewpoint-", raw.Config);
var dewPointCalculation = new ValueCalculation(
    [temperature, humidity],
    dewPoint,
    (time, sources) => CalculateDewPoint(sources[temperature].Value, sources[humidity].Value),
    new CalculationTriggerConfig { SourceTriggered = true, CoalescingDelay = TimeSpan.FromSeconds(2) },
    logger)
{
    Description = "Dew point"
};
dewPointCalculation.Initialize();
```

The `CalculationTriggerConfig` decides when a result is produced: on each source record (`SourceTriggered`), optionally waiting for a quiet `CoalescingDelay` so that sources updated at about the same time give one result, and/or on a fixed grid (`TimerInterval`, optionally shifted by a `TimerDelay`) when the host calls `Tick`.

- `ValueCalculation` writes the returned number. If a source value is `Missing`, the rule is not called and the result is `Missing`. The destination can be any flexible series, or a fixed series if all trigger moments lie on its grid (`ValueCalculation.Validate` checks this).
- `ContinuousDurationCalculation` reads the returned number as a condition (0 is false, any other number is true, `null` is unknown) and writes one record per episode with the number of seconds the condition stayed true without interruption, e.g. how long a window was open. While an episode is open, its running length is delivered through `RecordAdded` as a `Provisional` record that is not stored. Its destination must be a flexible series.

A rule that throws or returns NaN or infinity yields no result and is logged as a warning. A late source record before the latest result recomputes the affected results automatically. A calculation cannot be changed: to change one, dispose it, create and initialize a new one, and call `Recalculate` from the time the change applies.

## Things to keep in mind

- **Keep aggregators and calculations attached** whenever their sources change. They only learn of changes through the `RecordAdded` event. After changing a source in another way, e.g. while the program was not running, call `Recalculate(fromTime)` to repair the destination.
- **No cycles.** A series must not feed back into itself through aggregators or calculations. Such wiring is rejected with a `CyclicSeriesDependencyException` when the aggregator or calculation is initialized.
- **Thread safety.** All members of the series are safe to call concurrently, so data acquisition can write from several threads while a timer thread calls `FinishInterval` and `Tick`. Creating, wiring and disposing objects must not overlap with other calls on them. `RecordAdded` handlers run synchronously on the writing thread.
- **Batches.** To write many records at once, set `BufferRecordAddedEvent = true` on the series before and `false` after. The aggregators then process the batch once instead of once per record.
- **One writer per file.** A file series assumes that it is the only one that writes its files. Open each series once per process and give each series its own file name prefix.
- **Time zones.** A fixed series stores UTC times if its interval is at most the daylight saving offset of its time zone (usually 1 hour), and local times otherwise, so that daily and monthly slots start at local midnight. In a time zone without daylight saving time, it always stores local times. Open such a series with the same `TimeZone` every time. Flexible series always store UTC.
- **Testing.** `Aggregator.TimeProvider` and the `timeProvider` parameter of `FileFlexibleTimeSeries` take a `TimeProvider`, so tests can set the clock.

## License

MIT license. Copyright Yves Goergen.
