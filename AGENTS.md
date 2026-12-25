# Unclassified.TimeData

A .NET library that stores numeric time-series data in its own compact binary file format and derives aggregations and calculations from it, built for small hosts such as a Raspberry Pi.

## Build & test

The library targets .NET 9 and .NET 10. The solution is `Unclassified.TimeData.sln`.

```powershell
dotnet build Unclassified.TimeData.sln
dotnet test --project Unclassified.TimeData.UnitTests
dotnet test --project Unclassified.TimeData.UnitTests --filter "FullyQualifiedName~AverageAggregatorShould"
dotnet run --project TimeDataDump
dotnet run --project Playground
```

- `Directory.Build.props` sends all build output to `artifacts/` (`artifacts/bin/<project>/debug`, `artifacts/obj/...`), not to per-project `bin/obj`.
- `Directory.Packages.props` sets the versions of all NuGet packages (central package management). A `PackageReference` in a project file has no `Version` attribute.
- Unit tests use MSTest on the Microsoft.Testing.Platform runner; see Unit test guidelines.
- Every build of the library also packs it as a NuGet package (`GeneratePackageOnBuild`). The package metadata is in `Unclassified.TimeData.csproj`, and the root `README.md` is packed as the package readme, so it must exist and describe the current state of the library. `Unclassified.NetRevisionTask` sets the version from the git history at build time; don't add a `Version` property.

## Library constraints

- **.NET Native AOT compatible** (`IsAotCompatible=true` on the library). Do **not** introduce reflection, dynamic code, or anything that breaks trimming.
- Minimal or zero SBOM (besides .NET).
- **Goals**: efficient storage of time-series data with fast read/write, **few write operations** (target hardware includes Raspberry Pi – avoid rewriting large files), and minimal disk footprint.
- Custom binary file format – no third-party database. Fixed record length, numeric data only.

## Projects

- **Unclassified.TimeData** (net9.0 and net10.0, AOT-compatible): the library, with the storage, aggregation and calculation layers described under Architecture. Its only package dependency is `Microsoft.Extensions.Logging.Abstractions`.
- **Unclassified.TimeData.UnitTests** (net9.0 and net10.0): the MSTest tests; see Unit test guidelines.
- **TimeDataDump** (net9.0, `PublishAot=true`): a CLI demo that exercises the full pipeline against a temporary directory, and so also checks that the library works under Native AOT.
- **Playground** (net9.0): a scratch entry point for experiments. It references `TimeDataDump`.

## Architecture

The library has three main layers: **storage** (`Storage/`), **aggregations** (`Aggregations/`) and **calculations** (`Calculations/`). The core data carrier is the `TimeValue` struct (time + value + optional min/max + flags), packed so the time and `TimeValueFlags` share a single `ulong` (`TimeAndFlags`).

### Storage layer

`TimeSeries` (abstract) is the public surface. Below it sit an abstract **`FixedTimeSeries`** for the fixed, aligned grid (it implements the storage-independent grid reads `GetRange`/`GetLatest`/`GetFirst` on top of the abstract `Get`) and an abstract **`FlexibleTimeSeries`** for records at arbitrary times (it adds nothing to `TimeSeries`; it is the type to accept where any flexible series will do), each with a file and an in-memory implementation:

- **`FileFixedTimeSeries`** – single ring-buffer file (signature `TSDBfi`). Record slot is computed from time, so writes are in-place and bounded. Once created, the configuration (`StorageType`, `StorageFactor`, `Interval`, `Length`, `HasMinMaxValues`) is read from the file header; `TimeZone` is not stored and always comes from the given config. A different `Length` requires `allowRecreate: true`, which copies the records into a file with the new length; a different `Interval` throws, and other differences are ignored in favour of the file's values.
- **`MemoryFixedTimeSeries`** – the same fixed grid in a volatile in-memory ring buffer, no file and no persistence (starts empty each run). Used as a short-lived, on-demand regularizer for moving-statistics aggregators, where a persistent file would only add disk writes.
- **`FileFlexibleTimeSeries`** – one file per `Interval` chunk (signature `TSDBfl`). Files are opened lazily, kept in `openFiles`, and closed after a short idle timeout (`fileIdleTimeSpan`, default 10 s). `Interval` here is the *file* size, not the record interval; older files can be deleted via `PurgeFiles()` based on `Config.Length`, except for the file containing the latest record, which is always kept so a rarely written series never loses its current value.
  - `AddOrUpdate` only inspects the **last** record. If the new time matches it, that record is overwritten in place; if the new time is earlier, the file is marked unsorted and the record is appended. Updates and deletes targeting any *older* record therefore append a duplicate or a tombstone – the file grows. This is intentional: appends minimise write I/O on the target hardware (Raspberry Pi).
  - Deletes are written as records with `Flags = EmptyRecord` (use `TimeValue.EmptyFor(time)`). `HasEmptyRecords` in the header tracks their presence. From the read API's perspective a tombstone is indistinguishable from "never existed" – gone is gone.
  - Reads reconcile duplicates and tombstones lazily: unsorted-mode reads load the file into a `Dictionary<DateTime, TimeValue>` so later writes win, then filter out empty records. Sorted-mode reads use binary search (the header flag `IsSorted` tracks whether the file is sorted ascending by time) and assume no duplicates; `AddOrUpdate` always demotes the file to unsorted if that invariant would otherwise be broken.
  - `Optimize()` is the GC pass: it rewrites each file sorted and without empty records. Hosts are expected to schedule it (e.g. once a file's interval is complete, before the file becomes read-heavy) rather than have it run implicitly on every write.
  - The file maintenance members `Optimize`, `PurgeFiles`, `CloseFiles` and `GetLock` exist only here, not on `FlexibleTimeSeries`.
- **`MemoryFlexibleTimeSeries`** – the flexible series in a volatile `SortedList` under a lock, no file and no persistence (starts empty each run). Used where a flexible series must not touch the disk, e.g. by hosts' tests. Through the `TimeSeries` members it behaves like `FileFlexibleTimeSeries`: a record at the time of an existing one replaces it (also out of order), `TimeValue.EmptyFor(time)` deletes, reads never return empty records, `DoNotPersist` raises `RecordAdded` but stores nothing, min/max values read as 0 without `HasMinMaxValues`, and a record identical to the stored one is ignored. Differences: values keep their full precision (no `StorageType` quantization), and like `MemoryFixedTimeSeries` it reads no clock: `StartTime` is the latest record's time minus `Config.Length` (`DateTime.MinValue` while empty), older records are dropped when a newer record or a shorter `ChangeLength` moves it forward, and a record older than `StartTime` is neither stored nor raised. `Interval` has no meaning here beyond config validation.

`TimeSeriesFile` is the low-level paged I/O primitive used by both. Page size is 4096 bytes, max 16 cached pages, backed by a shared `ArrayPool<byte>`. `Stream.Length` is cached because reading it on Windows is a slow kernel call.

`TimeSeriesConfig` is immutable (`init`-only). Use `Validate(isFlexible)` before persisting a new series. For a fixed series, `Length` and `Interval` may be of different `Duration` kinds (months vs. ticks): `TimeSeriesConfig.GetMaxRecordCount` then sizes the ring buffer for the longest months (31 days per month of the length, 28 days per month of the interval), and the reads still check the exact calendar length, so the extra slots in shorter months hold only records that are no longer returned. The interval itself must not mix months and ticks.

`Duration` (ISO 8601 P… format, e.g. `"PT5M"`, `"P1D"`, `"P1M"`) keeps months separate from ticks because month length varies. It does **not** handle DST/timezones – convert to UTC first. Use `Duration.Parse(...)` rather than constructing manually.

### Aggregation layer

`Aggregator` (abstract) is the shared root: it wires a `source` `TimeSeries` to a `destination` `FixedTimeSeries`, manages source-event subscription and buffered-event coordination, and provides the `UpdateMinMax`/`UpdateFlags` helpers. **`IntervalAggregator`** derives from it with the fixed-interval state machine, and all the concrete tumbling aggregators derive from `IntervalAggregator`, the carry-forward ones through **`CarryForwardAggregator`**. The interval lifecycle is:

1. `Initialize()` – if destination is empty, replay source records within `destination.Config.Length` before the current time of `Aggregator.TimeProvider` (by default the system clock; a host sets it before this call); restore in-progress interval state if a partial record exists.
2. Live: `Add(record)` dispatches to `Start` (new interval), `Update` (newer record in current interval), `Finish` (close interval and move forward), or a restart of the current interval. Skipped intervals are filled with `Start`+`Finish` cycles.
3. `FinishInterval(currentTime)` lets callers finalize past intervals even without new data (so destination doesn't lag).
4. `Recalculate(fromTime)` detaches the event handlers, wipes destination records from `fromTime` onward, replays all source records, then re-attaches.

**Connectivity invariant**: an aggregator that maintains a destination must stay subscribed to its source whenever the source changes. Add or delete source records only while all aggregators are connected; making those changes while disconnected corrupts the destination and is unsupported. Consequently `Initialize` trims nothing: it re-seeds the still-open last interval and preserves the completed carry-forward fill beyond the last source record, so `FinishInterval` can resume from the destination's latest interval instead of regenerating the whole gap for an abandoned source. Orphaned destination records are cleaned up only on a live delete of the current last source record. To repair a destination after unsupported offline source edits, call `Recalculate(fromTime)`.

The `BufferRecordAddedEvent` mechanism on `TimeSeries` and the `destinationBufferedOverride` flag on `Aggregator` are how chained aggregators (e.g. 15s → 1min → 5min) avoid emitting one event per intermediate write. When source-buffering starts, destination-buffering is forced on for the duration.

Concrete interval aggregators: `AverageAggregator`, `SumAggregator`, `MinimumAggregator`, `MaximumAggregator`, `FirstAggregator`, `LastAggregator`, `DurationAggregator`, `DifferenceAggregator`, `CountAggregator`, `ChangesAggregator`.

`CarryForwardAggregator` is the base of the aggregators that carry an interval's last value into the following intervals (Average, Minimum, Maximum, First, Last, Duration). When the last record of an interval is added, corrected or deleted, its `UpdateFollowingIntervals` walks the following intervals up to the first one with records of its own and recomputes each through the aggregator's `RecomputeInterval`. That must use the same state building and value generation as `Start`, so that live processing and `Recalculate` give the same result; don't give the walk a computation of its own. A source delete that leaves an interval without a result removes its destination record through `IntervalAggregator.DeleteDestinationRecord`.

`MovingAggregator` (the other `Aggregator` subtree) computes a moving (sliding-window) statistic over a trailing window of a fixed-grid source, recomputing over the last `N = window / sourceInterval` source slots on each `Tick(now)` rather than keeping running state. Results are **end-stamped** (`(T - window, T]`). Concrete moving aggregators: `MovingAverageAggregator` (mean + distinct min/max range), `MovingMinimumAggregator`, `MovingMaximumAggregator`, `MovingSumAggregator` (also a moving count when pointed at a `CountAggregator` output). Min/Max include the still-open provisional source slot (and subscribe to source `RecordAdded` for sub-tick response); Average/Sum exclude it and are driven purely by `Tick`. A moving series is typically built on top of a fine fixed series (often an in-memory `MemoryFixedTimeSeries` regularizer wired by the host); a counter's windowed change is a `DifferenceAggregator` feeding a `MovingSumAggregator`, not a raw last-minus-first.

When implementing a new interval aggregator, follow the pattern: derive from `IntervalAggregator` (or `CarryForwardAggregator` if it carries values forward), implement `Start`/`Update`/`Finish`, always update `LastAddRecordTime`, and use `UpdateMinMax` / `UpdateFlags` helpers for consistency with rating propagation rules (Missing → Incomplete; max(rating) wins; Implausible/Incomplete/Provisional are sticky). Flag meanings: `Incomplete` = some source values were missing or excluded from the aggregation (persists after the interval is finished); `Provisional` = the aggregation interval is not finished yet, so the value can still change (set in the value-generation step, cleared when the interval is finished).

### Downsampling vs. statistics

There is an important conceptual line – even though both are implemented via the same `Aggregator` base class, they are *not* the same thing:

- **Downsampling** reduces temporal resolution **without changing the meaning** of the data. Raw 1-second samples downsampled to 5-minute averages still represent the same quantity ("indoor temperature"), just at lower resolution. The downsampled series is the same logical metric – the visualization layer is expected to pick the appropriate resolution automatically based on the displayed time range and pixel width, so plotting a year's worth of data doesn't have to read millions of raw points. Allowed functions are `avg` (with `min`/`max` carried alongside so detail isn't lost), and `first`/`last` for counter values. Discrete/state values cannot be downsampled.
- **Statistics** compute a derived quantity over each interval – `sum`, `count`, `diff`, `duration`, etc. The result is a **new metric with new meaning** ("energy consumed per hour" is not the same thing as "instantaneous power"), so it lives under its own topic and is *not* a substitute for the source at a coarser resolution. Statistics generally run on raw data only; downsampled input would distort the result (`diff` on already-averaged values, `sum` on already-summed values, etc.).

`DownsamplingSourceSelector` exists to make the downsampling case efficient. A typical setup has multiple resolution levels of the *same* downsampling function, e.g. raw → 15 s → 1 min → 5 min → 1 h → 1 d averages. Rather than building every level from the raw source (which would re-read huge ranges of data), the selector picks **the longest already-configured source duration that evenly divides the target duration** (and is shorter than it). So the 1 h average reads from the 5 min average, which reads from the 1 min average, and so on. Each level is cheap to maintain, and adding a new level only needs the next-finer one to exist.

When a host application configures downsampling, each resolution level is still stored as its own `FixedTimeSeries` metric – the UI groups them visually, but the storage and aggregator wiring treat them as independent series joined by the selector.

### Calculation layer

`Calculation` (abstract) is a **separate, parallel concept to aggregators**: it shares no base class or code with `Aggregator`, but deliberately mirrors its conventions (host constructs it and calls `Initialize()`, is driven by the host's clock through `Tick`, supports `Recalculate`, participates in the same notification-buffering mechanism). The full behavioural spec lives in `docs/spec/calculations-feature-spec.md`; the `spec §x.y` references throughout the calculation source and tests point into it, so consult it for the *why* before changing behaviour. `docs/spec/calculations-missing-tests.md` tracks test cases intentionally deferred from the first TDD round.

Two concrete kinds, used directly by hosts (no further subtyping is expected):

- **`ValueCalculation`** – reconstructs every source's value as of a target time by carry-forward (the most recent record at or before that time), runs the host-supplied `CalculationInstruction`, and writes the returned number. A `FlexibleTimeSeries` destination (file or in-memory) is always valid; a `FixedTimeSeries` destination is only permitted when every trigger moment is guaranteed to land on one regular grid (grid-aligned triggering, mutually divisible participating intervals, destination interval equal to the finest one). `Validate()` performs this check statically without touching data; the constructor runs the same check and throws on failure.
- **`ContinuousDurationCalculation`** – reads the instruction's returned number as a three-state condition (zero = false, non-zero finite = true, "nothing"/failure = unknown) and measures how long it stays continuously true, in seconds, writing one record per finished episode. Always requires a flexible destination, typed as `FlexibleTimeSeries` so a file or an in-memory series both work (episodes have arbitrary lengths and ends). This is **not** a substitute for `Aggregations.DurationAggregator`, which measures the fraction of a *fixed interval* spent in a value range; this calculation measures an *uninterrupted stretch* independent of any interval grid.

`CalculationInstruction` is the delegate both kinds share (`(DateTime targetTime, IReadOnlyDictionary<TimeSeries, TimeValue> sources) => double?`); the library never inspects it. It receives a reused, read-only-wrapped snapshot dictionary (rebuilt in place, never reallocated, once per evaluation) that must not be retained or mutated beyond the call. A thrown exception, a returned `null`, NaN or infinity are all treated uniformly as "no usable result" (reported through the optional `ILogger` at warning level; a single failed evaluation never crashes live processing or a back-fill).

Triggering (`CalculationTriggerConfig`): source-triggered, optionally coalesced with a quiet-window delay that folds records by their *recorded* timestamp rather than arrival time (so a delivered backlog spanning more than the delay still splits into separate results instead of collapsing into one); and/or timer-triggered, purely host-driven through `Tick`. Neither trigger is required, but using neither yields no output. The two "timer" ideas here are not the same thing despite the shared word: interval-tick results only ever advance when the host calls `Tick` (no library timer for that, mirroring the aggregators' `FinishInterval`/`Tick`), but the coalescing quiet window *is* driven by a real, calculation-owned `System.Threading.Timer` (`coalescingTimer` in `Calculation.cs`): `FoldIntoPendingGroup` arms it and `OnCoalescingTimer` fires `FlushPendingGroup()` on actual wall-clock time, independent of any `Tick` call. `Tick`, `Recalculate` and `Dispose` also flush a pending group synchronously first, so live processing and tests are not forced to wait on the real timer except to verify the debounce itself (see the `Thread.Sleep`-based live test in `ValueCalculationCoalescingShould`).

Notable non-obvious behaviour:

- A source record with an earlier timestamp than the latest result already produced triggers an automatic `ReplayFrom` (out-of-order correction), the same way aggregators recompute earlier intervals on a late record. This is normal live processing, distinct from a host-invoked `Recalculate`.
- `ValueCalculation` collapses a whole all-missing timer catch-up range (no source record anywhere in it) into a single written record instead of walking it tick by tick (`TryCollapseMissingRange`), because a missing snapshot cannot change from one tick to the next in that range.
- `ContinuousDurationCalculation`'s live running value (the elapsed seconds of an open episode) is delivered through the destination series but never persisted to disk, using the storage layer's `ProcessingFlags.DoNotPersist` (`Storage/ProcessingFlags.cs`, added specifically to support this feature and intended for a future de-noising feature too). Each re-emission first revokes the previous one (an empty `DoNotPersist` record at its own time), and the running value is revoked again before the episode's real, persisted final record is written. At clean shutdown (`Dispose`) exactly one persisted checkpoint record (flagged `Provisional`, value = running seconds, or `-1` when idle) is written so a restart can resume cheaply instead of replaying history; whether a restart resumes, finalizes the checkpoint as `Incomplete`, or reconstructs from scratch depends on the downtime measured against `MaxContinuousDowntime` (spec §5.7).
- Both kinds reject cyclic wiring at `Initialize()` via `ConnectSourceEdges()`, the same graph-based check aggregators use (see Thread safety above).

Known pre-existing gap, not calculation-specific: `Recalculate` unsubscribes from its sources for the duration of the replay, so a source record written concurrently on another thread during that window can be silently dropped. See `docs/spec/recalculate-concurrency-issue.md` for the analysis and the proposed fix (hold-and-resync instead of unsubscribe); it applies equally to `Aggregator.Recalculate` and is not yet fixed.

### Time-zone handling

`TimeValue` and the public API accept both UTC and local times: a `DateTime` with `Kind=Utc` is treated as UTC, anything else as local time in the series' configured `TimeZone`. `TimeSeries.AdaptTimeZone` is the central conversion helper – call it before storing/comparing times across the boundary. The `TimeValueFlags.Local` flag is in-memory only and must never be written to disk.

### Thread safety

The library is **thread-safe by contract**, because its host application may drive one series from several threads at once: e.g. data acquisition writes from per-interface I/O threads, while a timer thread drives `FinishInterval`/`Tick` on the aggregators and calculations that feed off those series. Keep it that way when adding code.

- **`TimeSeries` and all implementations**: every member is safe to call concurrently. Reads, writes, `Flush` and `Optimize` may overlap. The per-instance `locker` covers the file handles, the page cache, the `openFiles` map and the idle-close timer callback.
- **`Aggregator` / `Calculation`**: `Initialize`, `Recalculate`, `Tick`, `FinishInterval`, `Add` and the source event handlers all serialize on the type's own `locker`. A new public entry point that touches aggregator or calculation state must take it too.
- **Construction, wiring, `ChangeLength`, `Delete` and `Dispose`** are caller-synchronized. The host must not create, rewire or dispose an object while another operation on it is in flight.

Two rules make this work and are easy to break by accident:

- **Event handlers run outside the series locks.** `RaiseRecordAdded` is deliberately called after the storage `lock` block is left, so a handler may write back into the same series without deadlocking. The `RecordAdded` buffer therefore has its own `bufferLock`, and the flush in the `BufferRecordAddedEvent` setter snapshots and clears the buffer under that lock but raises the events outside it. Never invoke an event while holding a lock, and never leave shared state outside one just because the surrounding method looks single-threaded.
- **Locks are acquired in DAG order only**: aggregator/calculation `locker` → destination series lock → downstream handler's `locker`. Since aggregators always write *downstream*, no cycle can form. A back-edge (a series feeding, directly or transitively, into itself) is unsupported and rejected at two levels. When an aggregator or calculation goes live in `Initialize`, it registers its source→destination edges on the series graph (`TimeSeries.ConnectDownstream`, guarded by the static `graphLock` taken only at wiring time) and a reachability check throws `CyclicSeriesDependencyException` before the new edge carries any record, so a cyclic wiring never starts. This structural check is thread-independent, so it also rejects a cycle that would otherwise only deadlock across threads. As a backstop for a cycle formed *outside* that graph (e.g. a raw `RecordAdded` handler a host attaches directly, which registers no edge), `RaiseRecordAdded` keeps a per-thread chain of the series currently propagating and throws the same exception when a series would re-enter its own propagation, before the single-threaded event chain re-enters an aggregator's `locker` (which `System.Threading.Lock` allows recursively on one thread) and overflows the stack. The backstop only sees one synchronous chain, so a cycle it is left to catch that is driven from two threads at once can still lock-order-deadlock. Hosts must not wire a cycle.

## C# coding guidelines

### Format

- Tabs for indentation.
- File-scoped namespaces.
- Braces around a single-line body of an `if` statement are optional, but if any branch needs or has braces around the body, add them to all other branches as well. Always add braces around the body of other statements (loops, locks etc.).
- Wrap a method chain such as a LINQ query before each `.`, with one call per line, indented one level deeper than the statement. A short chain may stay on one line.
  ```csharp
  return records.Values
  	.Skip(FindFirstIndexFrom(fromTime))
  	.Take(count)
  	.ToList();
  ```
- Wrap a conditional expression after `?` and `:`, so that both stay at the line ends like other operators. A chained conditional starts on a new line and puts each condition with its result on one line, with the fallback last.
  ```csharp
  ConditionState state =
  	!TryEvaluate(targetTimeUtc, out double value) ? ConditionState.Unknown :
  	value != 0 ? ConditionState.True :
  	ConditionState.False;
  ```

### Naming

- Name a boolean member, parameter or local as a statement, usually with `Is`, `Has` or `Use` (`IsSorted`, `HasMinMaxValues`, `UseUniversalTime`).
- Name tuple elements in PascalCase, like properties: `(DateTime Time, double Value)`.
- Name a method that raises an event `Raise<Event>` (`RaiseRecordAdded`). Name an event handler method `Handle<Source><Event>` (`HandleSourceRecordAdded`), or `Handle<Event>` if the class handles that event from a single source only, and name its parameters `sender` and `args`. Use the `Handle` prefix for event handlers only. An override of an `On<Event>` method that a base class defines keeps its name.
- Don't add the `Async` suffix to new asynchronous methods. Use it only to tell an asynchronous method from a synchronous one with the same name (`FlushAsync` next to `Flush`), or where an interface or base class prescribes it.
- Name a point in time that is known to be UTC with a `Utc` suffix (`targetTimeUtc`); name a local time with a `Local` suffix. A time that the public API accepts as either (see Time-zone handling) has neither suffix until `TimeSeries.AdaptTimeZone` has converted it. Use `TimeSpan` for durations of a fixed length and `Duration` where months can occur; where a duration has to be a plain number, its name ends with the unit (`delayMs`).

### Language

- `Nullable` and `ImplicitUsings` are enabled in all projects, each in its own `.csproj`.
- Use the explicit language type keyword instead of `var` for simple types.
- Use `""` instead of `string.Empty`.
- Anchor a match of a whole string with `\z`, not `$`, which also matches before a final `\n`. Match ASCII digits with `[0-9]`, not `\d`, which matches any Unicode digit that `int.Parse` rejects.
- Catch specific exceptions. A broad handler (`catch (Exception)`, bare `catch` or an empty catch block) must not hide an exception without a discoverable reason: it logs the exception, handles it in an obviously proper way, e.g. by reporting an error result to the caller, or has a comment that says why the exception is ignored. A log call needs no additional comment. Rethrow with `throw;`, or wrap the caught exception as `InnerException` of a new one. Throw the most specific exception type that applies, e.g. `ArgumentNullException` rather than `ArgumentException`, and `UnreachableException` for a case that cannot happen.
- Never drop a `Task` unobserved: its exception would go unnoticed, or end the process if it escapes an `async void` method. Await or return it; a test that calls an asynchronous method is itself declared `async Task`.
- Read the time and wait only through the host's `TimeProvider`: `GetUtcNow`, `GetLocalNow`, `LocalTimeZone`, `GetTimestamp` with `GetElapsedTime`, `Task.Delay` with the provider, and `CreateTimer`. Never call `DateTime.Now`, `DateTime.UtcNow`, `DateTime.Today`, `Stopwatch`, `DateTime.ToLocalTime`, `DateTime.ToUniversalTime`, `TimeZoneInfo.Local`, `Thread.Sleep` or `Task.Delay` without a provider. Convert between UTC and local time in the series' configured `TimeZone`, through `TimeSeries.AdaptTimeZone`. Static code takes the time or the zone as a parameter. Aggregators get the provider through `Aggregator.TimeProvider` and `FileFlexibleTimeSeries` through its `timeProvider` constructor parameter, both defaulting to `TimeProvider.System`; a type that one of them creates gets the same provider passed in. Some code still uses the real clock and is no pattern for new code: the coalescing timer in `Calculation`, the `Stopwatch` and the idle-close timer in `FileFlexibleTimeSeries`, and the `TimeZoneInfo.Local` default of `TimeSeriesConfig.TimeZone`.

### Structure

- Prefer early returns over nested conditions: handle invalid and trivial cases first and keep the main path at the lowest indentation level.
- Keep a member within 100 lines from its declaration to its closing brace; the XML doc comment above it does not count. About 50 lines fit on one screen and are the better size. A member that a task adds or makes longer must stay within the limit, so the task splits it: extract coherent parts into methods that return what they compute rather than set the caller's variables, so that every assignment stays visible in the caller.
- Order the members of a type: fields (readonly fields holding injected services first, then other readonly fields, then mutable fields), constructors, events, properties, public methods, private methods, and nested types last.
- A file holds one main type and is named after it. An interface whose only implementation is the main type may precede it in the same file. Small types that belong to the main type, such as its `EventArgs` classes and the enums of its properties, go into the same file below it (`DurationUnit` in `Duration.cs`).
- Split a large class that serves several domains into partial class files named `<Class>.<Domain>.cs`, e.g. `TimeSeries.Graph.cs`. The main file `<Class>.cs` keeps the constructor and the fields and helpers that several parts share; a field or helper that only one part uses goes into that part's file.
- The first member of an enum is its default value: `None` (`TimeSeriesStorageType.None`), `Unknown` (`ConditionState.Unknown`) or the natural initial state, such as `Off`.

### Messages

- Write log messages as message templates with named placeholders in PascalCase, never with string interpolation, and without a trailing period. A log message is a single statement: join a second part with a comma or semicolon instead of starting a new sentence. Refer to an entity by its name in escaped quotes (`"Calculation \"{Description}\" instruction returned an invalid value ({Value}) at {TargetTime}"`).
- Write exception messages as a short sentence that names the problem and ends with a period: `"Invalid file signature."`, `"Cannot round to a zero-length duration."`.

## General coding guidelines

- Code symbols (classes, functions, variables etc.), log messages (`ILogger`) and exception messages in English only.
- When adding new methods/functions, sections or similar to a set where existing entries are sorted in alphabetical order, also insert new elements in alphabetical order. When renaming elements, move them to maintain the sort order.
- Never use EN-DASH (U+2013), EM-DASH (U+2014) or MINUS (U+2212) in code comments; find other ways to phrase it, e.g. using colon, semicolon or a new sentence and use a regular hyphen for maths or exceptional cases.
- Keep lines within 100 chars, counting a tab as 4 columns. Go past that only where a break would hurt readability or deviate from similar lines nearby, and rarely past 120. An auto-property declaration such as `public Type Name { get; set; }` stays on one line even when it is longer: once it is wrapped, the formatter requires the accessor braces on lines of their own, which is worse.
- When wrapping calls, either move all call arguments together on the next line, or move each argument on its own line. Never place more than one argument in a line where all arguments span multiple lines. When wrapping arguments, always wrap the first argument and don't keep it on the line with the method name. Only deviate from this rule for groups of adjacent short arguments that belong together, e.g. coordinates with x and y, or maps with key and value, and where the line length limit is not exceeded.
- Files use CRLF line endings unless LF endings are necessary (e.g. for Bash scripts), and `.gitattributes` disables git's line ending normalization, so write new and edited files with CRLF. A tool that can only write LF endings needs a conversion of each file it creates to CRLF, with `unix2dos <file>...` in Git Bash, which keeps UTF-8 without BOM; edits keep a file's existing endings.
- Files use UTF-8 encoding without BOM.

## Comment policy

- Comments in English only.
- Wrap comments at 100 chars, with tab indentation of 4 columns, if the comment is multiple lines long. Single-line comments up to 120 chars are acceptable inside a body. Exceeding that makes side-by-side comparisons harder to read.
- Preserve existing comments verbatim unless your own change makes them incorrect.
- Don't compare with a previous version of the code, only mention what is there now.
- When mentioning a code symbol (e.g. an enum flag like "Complete" in PascalCase) that happens to be an adjective or other existing word, preserve the symbol's casing for differentiation.
- Magic values:
	- A literal a reader cannot name gets its name, not a sentence: `0xef   // UTF-8 BOM`. If the value appears in several places, consider giving it (and related values) a named constant instead of a comment.
	- A literal needs a reason only when a reader cannot tell from nearby code whether it is right: a margin or timing threshold, a value that must match something outside this file, or an exception carved out of a range.
	- A size or count whose only job is to fit its content needs neither; if it is wrong, the result shows it.
	- When the non-obvious part is the approach rather than the number, that is a rejected alternative, not a magic value.
- When you find a comment that already disagrees with the code, treat it as a bug to report, not a wording problem to fix silently. Possibly the code is wrong.
- When you find commented-out code that would need to be updated with your changes, report it.
- Do not invent a rationale to fill a comment; if the reason is unknown, state only what is known.

### Comments inside a body

- Only comment code whose purpose isn't obvious from naming.
- One short line per comment; no full sentences, no trailing periods.
- A comment that carries a reason rather than a label may run longer and be written as sentences, with normal punctuation.
- Never restate what the code does ("// increment counter").
- Don't add comments to code that had none, unless the logic is non-obvious.
- A comment explaining an absence has nothing to attach to, so it has to be phrased as a statement about what is there.
- Put three spaces between code and a trailing `//` comment on the same line.

### Function and class header comments

- Open with one short line, phrased so that someone scanning search results can tell whether it is relevant to them:
	- third person without a subject for anything that acts (`Notifies of a new record that was added to the time series.`) or defines (`Defines the storage type for time series data.`)
	- a plain noun phrase for anything that only holds a value (`The series this one feeds.`)
- Use one of the two forms throughout a type; do not mix `Gets or sets the ...` and `The ...` for properties in the same class. In an existing type, keep the form it already uses.
- Add more only where a reader needs it in order not to break the code, and cannot get it from the code itself or its immediate surroundings (examples below). Having nothing to add is the normal case.
	- an ordering constraint
	- an invariant
	- coupling to something in another file
	- a protocol detail
	- an approach that was tried and does not work
	- why something a reader would expect to find is deliberately absent
- Prefer explaining why over what. The test is whether a reader could recover the sentence at a glance from the body itself; if they could, cut it.
- When adding or changing a public, protected or exported member, give it a comment that at least states what it does. Also describe private members where it provides value and cannot easily be derived from the code. Prefer a more descriptive name over a simple description, e.g. `modifiedPartitions` instead of `partitions` with a comment stating "the partitions that were modified".
- Use XML doc comments with a `<summary>` element for the most important part and an optional `<remarks>` for details or the why. `<param>` and `<returns>` may be omitted if obvious from the names; but must be complete if used. An `async Task` method without a true return value needs no `<returns>`. Keep `<param>` tags and contents in one line and indent wrapped lines with two spaces. Use `<para>` for longer remarks.
- In XML doc comments, refer to types and members with `<see cref="..."/>` and to parameters with `<paramref name="..."/>` (or `<typeparamref name="..."/>`), so the references follow renames.
- The library generates its XML documentation file (`GenerateDocumentationFile`), so the build warns about a public or protected member without a doc comment (CS1591), an ambiguous or unresolved `cref` (CS0419, CS1574) and a `<param>` tag that does not match the parameters (CS1572, CS1573). A change adds none of these warnings to the members it touches.

## Unit test guidelines

### Projects and naming

- Unit tests live in `Unclassified.TimeData.UnitTests/` (MSTest). A test class is named `XxxShould` after the type whose behaviour it shows.
- A test where the operation reports to its caller that it did not do what was asked (it throws, returns an error result or `false` from a `Try` method, or a generator reports a diagnostic) goes into a second class `XxxShouldFailTo` next to it. Its method name is the attempted operation with the condition that prevents it, completing that sentence (`DurationShouldFailTo.ParseComponentTooLarge`), not the check that detects it. A type gets an `XxxShouldFailTo` class only when it has such tests. An abstract test class shared by several implementations gets an abstract `XxxShouldFailTo` counterpart in the same way (`FlexibleTimeSeriesShouldFailTo`).
- A test where the type declines, ignores, skips or limits something without reporting it shows ordinary behaviour and stays in `XxxShould`, named with the verb of the outcome (`IgnoreRecordOlderThanLength`). What a failed operation leaves behind, such as state it keeps or rolls back, is also a behaviour of its own in `XxxShould`.
- Each `[TestMethod]` covers exactly one behaviour. Name it in concise PascalCase that completes the `XxxShould` sentence, without articles unless the name would be misread without them (`CarryForwardFromPreviousInterval`, not `CarryTheValueForwardFromThePreviousInterval`).
- A behaviour is what the code must do on one input or event, with all its required effects, which a test may check with several assertions. Parts of a test that depend on conditions of their own, which could each be varied and tested apart, belong into tests of their own.
- A test file mirrors the directory and namespace of the type under test: `Unclassified.TimeData/Storage/FileFixedTimeSeries.cs` is tested in `Unclassified.TimeData.UnitTests/Storage/FileFixedTimeSeriesShould.cs`, namespace `Unclassified.TimeData.UnitTests.Storage`. Split a large test class into partial class files by domain, like other classes.
- A type whose tests would make one class too large may have one test class per entry point or per partial file, named `<Type><Domain>Should` (`AggregatorInitializeShould`, `ValueCalculationTickShould`). This also avoids clashing method names where the parts have mirrored APIs.
- Variants of one behaviour are `[DataRow]`s of one test method, or `[DynamicData]` where several tests share the rows, not separate methods.
- Separate arrange, act and assert by blank lines.
- A test method has a one-line `<summary>` that says what it checks ("Checks that ..."), and may add what its name cannot say. A test class has a one-line summary on its main part, and `<remarks>` where a reader needs them to understand its setup, such as the series it creates or the files it expects in its directory.

### Assertions

- Assert only with the `Assert` class, never with `CollectionAssert` or `StringAssert`: `Assert` has the string checks (`StartsWith`, `EndsWith`, `Contains`, `MatchesRegex`) and the collection checks.
- Write the expected elements of a collection as a collection expression: `Assert.AreSequenceEqual([1.0, 2.0], values)`. `AreSequenceEqual` compares in order, or in any order with `SequenceOrder.InAnyOrder`, and accepts any sequence as the actual value, so it needs no `ToArray()`. Use it for every collection whose elements compare by `Equals`, such as strings and numbers.
- Use `Assert.AreEquivalent` only to compare structured objects by content, such as a `TimeSeriesConfig` or a list of them, which have no value equality. It compares in order and deeply: it recurses into public properties and fields, nested collections and dictionaries, and ignores an `Equals` override that comes without `IEquatable<T>`. Don't use it for collections of values: it is ambiguous with its span overloads when the actual value is an array, and it has no option to ignore the order.
- Assert an expected exception with `Assert.ThrowsExactly<T>` (or `ThrowsExactlyAsync<T>`), which returns the exception for further checks of its message. The exact type is part of the behaviour that callers rely on (`CyclicSeriesDependencyException`). Use `Assert.Throws<T>` only where the code under test promises a base type and leaves the derived type open.
- Use the most specific assertion method for the expectation (`IsFalse`, `IsNull`, `HasCount`, `IsEmpty`, `Contains`, `IsLessThan`, `EndsWith` etc.) rather than `Assert.AreEqual` or `Assert.IsTrue` with a computed value, so that a failure reports the actual value and the MSTest analyzers raise no suggestion.

### Where test knowledge goes

- This file only holds what applies to more than one test class. A detail of one test helper goes into the helper's header comments, and a detail of one test class into its `<remarks>`.

### Test project setup

- The library makes its internal types visible to the test project with `InternalsVisibleTo` (in `Unclassified.TimeData.csproj`), so tests call them directly instead of making them public.
- Run the tests with `dotnet test --project Unclassified.TimeData.UnitTests`. `global.json` selects the Microsoft.Testing.Platform runner, so the test project must keep `EnableMSTestRunner`.
- A test class that needs its `TestContext` declares the property `public TestContext TestContext { get; set; }` in its main file, not as a constructor parameter. The property follows the fields and precedes the constructor and the other members. In a file that groups its members in `#region` blocks, it goes into a `Properties` region, after the `Private data` region if there is one. MSTest sets the property on each new instance of the class before it runs the test. Pass `TestContext.CancellationToken` only to a parameter that means "stop waiting", never to one that cancels the operation under test as part of its behaviour.

### Test doubles

- Use real collaborators, not a mocking library. The only boundary to the outside world is the file system: a test of a file series uses a real temporary directory that it deletes afterwards (`TempDirectory`, which the fixtures below own). Where a test needs to observe a collaborator, a small helper derives from the real type or implements the real interface: `CountingFlexibleTimeSeries` counts the read calls of a `FileFlexibleTimeSeries`, `CapturingLogger` records log calls, and `FixedTimeProvider` is a clock that stands still.
- Keep shared test setup in helpers in a `TestSupport/` directory of the test project, namespace `Unclassified.TimeData.UnitTests.TestSupport`, which the test project imports globally.

### Test data

- Feed the code under test its data the way it receives it in operation. Data that arrives by another path can have a different shape or timing, and the test would fail, or pass, for a reason that does not occur in operation.
- Add source records through `AddOrUpdate`, so that the `RecordAdded` events reach the aggregators and calculations as they do in a host, rather than calling an aggregator's `Add` directly, unless `Add` is the behaviour under test.
- Build timestamps from `TestHelper.TestAnchorDate` (a fixed UTC date) with `fixture.At("6:00")`. The argument is an offset from the anchor in standard `TimeSpan` format, so `"6:30"` is +6:30 and `"2.05:00"` is +2 days 5:00 (negatives like `"-2.04:00"` work too). Never call `DateTime.UtcNow` directly from a test. A test that depends on the clock sets `Aggregator.TimeProvider` or passes the `timeProvider` of `FileFlexibleTimeSeries`, with a `FixedTimeProvider`: on the system clock, the fixed anchor lies outside the length of every series. `SeriesFixture` and `CalculationFixture` create their file series on a `Clock` that stands still at `TestHelper.TestClockOffset` after the anchor; an aggregator whose `Initialize` replays existing source records gets `TimeProvider = f.Clock`.
- Derive an expected value from the specified behaviour, never by running the code under test and copying its output: a test that only records what the code does cannot find a bug in it.
- Show the values that the expected result depends on in the test itself, not only as a helper's default. Otherwise a change of the default breaks the test or, worse, lets it pass without checking anything.

### Shared state

- A test never depends on what an earlier test left behind: it creates the series and the files it needs itself.
- Tests run in parallel per method (`MSTestSettings.cs`). Mark a test that changes static state `[DoNotParallelize]`, on the line of `[TestMethod]`: `[TestMethod, DoNotParallelize]`.
- A test that changes static state restores it in `finally`, in addition to being marked `[DoNotParallelize]`, so that later tests see the original value.

### Aggregator tests

The aggregator tests need to verify state that accumulates across many source records, so they centre on `SeriesFixture` plus its `Step` helper rather than naive `Assert.*` chains.

- **Setup**: use `SeriesFixture` (`TestSupport/SeriesFixture.cs`) for tests that need a `FlexibleTimeSeries` source + `FixedTimeSeries` destination. It owns the temp directory, both series, and the captured `RecordAdded` event payload, and disposes everything on test exit. The destination defaults to `SeriesFixture.DefaultHourlyDestConfig()`, without min/max values. A test whose expectations depend on the destination's min/max values (e.g. through `AssertDestAtWithMinMax` or `AssertRecordWithMinMaxNoTime`) passes `SeriesFixture.DefaultHourlyDestConfigWithMinMax()` as `destConfig`, so the dependency is visible in the test; without it, the min/max values read back as 0. Moving aggregators use `MovingFixture` instead.
- **Loop tests**: for temporal-accumulation flows where each new record's assertion depends on prior records, use `fixture.Step(index, addTime, addValue[, addFlags], f => { ... })`. `Step` builds a record at `addTime` (relative to the anchor), calls `Source.AddOrUpdate`, runs the assertion lambda, **catches the failure**, tags it with `[step N]`, and continues – so one bad expectation does not hide the next ten. Call `fixture.AssertAllStepsPassed()` once at the end of the loop to surface collected failures (the fixture's `Dispose` fails loudly if you used `Step` but forgot this call). Use `StepNoAdd(index, ...)` for assertions about state changes triggered by something other than a new source record (e.g. `aggregator.FinishInterval`).
- **Scenario tests**: name them so they complete the `XxxAggregatorShould` sentence (e.g. `AggregateUnratedValues`, `CarryForwardFromPreviousInterval`). Build the scenario from the minimum number of records needed to demonstrate the rule; don't replay an unrelated canonical sequence as setup. Keep the record times/values self-explanatory (prefer half/quarter hours, or 6-minute steps when finer time-weighting is needed) and comment only the non-obvious. **Records placed exactly on an interval boundary skip the aggregator's carry-forward path** (the previous interval's last value is only carried into a new interval when the new interval's first record is some time *after* the boundary) – so put scenario records a few minutes into the interval (e.g. `f.At("10:15")`, not `f.At("10:00")`) when you want to exercise that behavior; `SuppressCarryForwardForRecordAtIntervalStart` tests the opposite. The `IgnoreRecordOlderThanLength` and `UpdatePastIntervalsWhenOutOfOrderEarlierTime` tests in each aggregator file are the template for a minimal standalone scenario.
- **Convenience asserts**: `fixture.AssertDestAt("6:00", expected[, flags])`, `AssertDestAtWithMinMax("6:00", value, min, max[, flags])` (only AverageAggregator emits distinct min/max), `AssertDestEmptyAt`, `AssertDestMissingAt` – all pick up the current step index automatically inside a `Step` block so failure messages remain self-identifying.
- **Changed expectations**: when an aggregator change makes a test fail, first decide from the rule the test is named after whether the change or the test is wrong. Compute the new expected values from that rule by hand (e.g. the time-weighted average from the record times and values in the test), never from what the code now produces, and show a non-obvious computation in a comment next to the assertion. The failure messages of the `AssertDest…` helpers report the actual values to compare with.
- **Coverage for a new aggregator**: provide one focused test per behaviour. The sub-points below define the standard catalogue and the aggregator-specific expectations to assert.
  - **Scenario catalogue** (mirror across aggregators so they compare side by side): `AggregateUnratedValues`, `AggregateRatedValues`, `AggregateValuesWithOtherFlags`, `AggregateWithMissingRecordInInterval`, `MarkIntervalMissingWhenAllRecordsMissing`, `CarryMissingForwardToFollowingIntervals`, `CarryForwardFromPreviousInterval`, `CarryForwardAcrossSkippedIntervals`, `AggregateOutOfOrderRecordsWithinInterval`, `FinishIntervalForcesCompletion`, plus `CarryForwardPreservesRatingsAndFlags` and `SuppressCarryForwardForRecordAtIntervalStart` for carry-forward aggregators. Use the *same* record times/values per scenario across aggregators; only the expected outputs differ.
  - **Rating/flag handling is aggregator-specific** – assert the actual behaviour: Average/Minimum/Maximum propagate ratings (max-severity wins) and OR in Implausible/Incomplete/Provisional; Sum and Difference ignore ratings but pass Implausible/Incomplete/Provisional through; Duration, Count and Changes ignore every flag except Missing (Duration has no `CarryForwardPreservesRatingsAndFlags` test for that reason, and Count and Changes do not carry forward at all); First and Last pass through only the chosen record's rating and flags. First does not mark a still-open interval `Provisional` like the others: its first value is final once chosen, so First sets `Provisional` only on an interim all-missing open interval (which a later non-missing record would replace).
  - **Incomplete vs. Provisional in expectations**: assert `Provisional` for a still-open (unfinished) interval and `Incomplete` for missing or excluded source data; both apply at once when an unfinished interval already contains missing/excluded records. A finished interval keeps `Incomplete` but never `Provisional`.
  - **Missing handling**: Missing always raises Incomplete for the accumulating aggregators, and an all-missing interval becomes Missing (Sum, Count, Changes), stays empty (Difference, which needs two valid records to compute anything), or is marked Missing and carried forward (Average/Minimum/Maximum/Duration/First/Last). Count excludes missing records from the count; Changes cannot count a change across a missing baseline (like Difference's default), so the record after a missing one is not counted but still becomes the next baseline. First and Last skip missing records when choosing the value, so a missing record alongside a valid chosen value neither changes the value nor raises Incomplete; only an all-missing interval is marked Missing. For First that all-missing interval is also `Provisional` while still open, because a later non-missing record would become the first value and replace it.
  - **One fixed set-up per test**: `DurationAggregator` uses a single value-range set per method and adds dedicated `AggregateDurationFor{SingleValue,FiniteRange,OpenRange,MultipleRanges}` tests for the range kinds; aggregator-specific gaps get their own methods (e.g. `DifferenceAggregator` adds `IgnoreChangesExceedingMaxChangeRate` and `NegateDifferences`; `FirstAggregator` adds `MarkMissingProvisionalUntilFirstValueArrives`).
  - **Structural tests round out coverage**: `IgnoreRecordOlderThanLength`, `UpdatePastIntervalsWhenOutOfOrderEarlierTime`, `AggregateExistingData` (`Initialize` replay from an existing source), and `AggregateTwoLevels`/`AggregateTwoLevelsWithMissing` (chained aggregation); still exercise `Recalculate(from)` and `Initialize` resume-from-partial-interval where relevant.

### Calculation tests

Calculation tests (`Unclassified.TimeData.UnitTests/Calculations/`) use `CalculationFixture` instead of `SeriesFixture`: it owns a temp directory plus `Flexible`/`Fixed` source and destination series, and `Capture(destination)` records every record the destination emits, persisted or not, into `Emitted`. This matters because a `ContinuousDurationCalculation`'s live running value and its revocation only ever appear as emitted (`ProcessingFlags.DoNotPersist`) records, never as something `Get`/`GetRange` can read back.

### Flexible series tests

The behaviour both flexible series share lives in the abstract `FlexibleTimeSeriesShould` (`Unclassified.TimeData.UnitTests/Storage/`), which creates its series through the abstract `CreateSeries` and is run by `FileFlexibleTimeSeriesShould` and `MemoryFlexibleTimeSeriesShould`; the shared failure tests live in `FlexibleTimeSeriesShouldFailTo` in the same way. Put a new behaviour test there unless it concerns files (persistence across instances, file layout, sorting, `Optimize`, `PurgeFiles`, idle closing) or only the in-memory retention.
