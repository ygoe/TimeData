# Calculations feature specification

> Status: draft for review. This document describes a planned feature of the
> `Unclassified.TimeData` library in plain language. It contains no source code, only
> descriptions of intended behaviour. It is meant to be readable without programming knowledge.

## 1. Purpose and overview

A **calculation** takes one or more existing time series as input, runs a host-supplied rule over
their values, and writes the results into another time series. It is the library's way of deriving
a new series from existing ones, for example "outdoor temperature minus indoor temperature",
"outside light relative to sun elevation", or "how long the door has been open".

There are **two kinds** of calculation, provided as two independent components:

1. **Value calculation** (`ValueCalculation`) - turns source values into a new **value** at each
   point in time (a number to a number).
2. **Continuous duration calculation** (`ContinuousDurationCalculation`) - turns source values into
   a **length of time** (seconds). It watches for a yes/no condition and measures how long that
   condition stays continuously true.

Both are configured and driven by the **host application** (the program that uses this library, such
as *Hausgeist* or *LogState*). The library provides the machinery; the host provides the actual rule
(the "instruction"), the series to read from and write to, and the trigger settings.

## 2. Relationship to aggregators

The library already has **aggregators** (averages, sums, durations over fixed intervals, moving
statistics, and so on). Calculations are a **separate, parallel concept**. They do not share code or
a base class with aggregators and are not a kind of aggregator.

They do, however, **mirror the aggregators' conventions** on purpose, so the two families feel
consistent to a host that already uses aggregators:

- The host creates a calculation with the correct series instances and all options, then starts it.
- A calculation subscribes to its sources' "record added" notifications to react to new data.
- A calculation can re-run over past data on request (`Recalculate`).
- A calculation participates in the same buffering mechanism that prevents a storm of notifications
  when many records are written at once (important for chains of series).
- A calculation is **driven by the host's clock**: like the aggregators' `FinishInterval`/`Tick`, it
  owns no timer of its own; the host calls a `Tick` method (3.4) at the moments it wants timer
  behaviour.

Calculations live in the library's existing (currently empty) `Calculations` area.

### Naming

- `Calculation` - a shared base holding the common multi-source machinery (if a base is needed).
- `ValueCalculation` - the value-to-value worker.
- `ContinuousDurationCalculation` - the value-to-duration worker.

These two workers are **siblings**: independent, usable on their own.

## 3. Key building blocks (shared by both kinds)

### 3.1 Sources, destination, instruction

- **Sources**: zero or more input time series. (Zero is allowed: a calculation whose rule depends
  only on time, such as a solar-position formula, needs no source. The common case is one or more.)
- **Destination**: exactly one output time series the results are written into.
- **Instruction**: a piece of host-supplied logic that does the actual computation. The library
  never looks inside it. It could be a formula interpreter, a lookup table, or anything else.

### 3.2 The instruction (the rule)

The instruction is a single callback supplied by the host. Each time the calculation needs a result,
it calls the instruction with:

- the **target time** the result is being computed for, and
- a **snapshot** of every source: each source's identity together with its value **as of that target
  time** (see carry-forward below). Each source contributes **exactly one value**; the host's rule
  never has to deal with the library's internal bookkeeping.

The instruction returns **a single number, or "nothing"**:

- a number is the result;
- "nothing" (a null result) means "no result for this moment" - the library writes nothing.

The **same instruction shape is used for both kinds** of calculation. The continuous duration
calculation simply reads the returned number as a yes/no value: **zero means false, any non-zero
number means true**. There is no separate true/false type. "Nothing" there means "unknown" (see
3.10 and 6.2).

The instruction sees each source's full record (including its quality flags and optional
minimum/maximum), so a rule may inspect them, but it only ever produces a single number.

### 3.3 Carry-forward: a source's value "as of" a time

Between two records, a source is considered to **hold its last value** until it next changes (a step
function). The value of a source **as of time T** is therefore its most recent record at or before T.

This single idea underlies everything:

- the live "current value" is just the value as of the newest moment seen;
- recomputing a past moment means reconstructing every source's value as of that past moment by
  reading the series.

A calculation therefore **reads historical records** from its sources, not just live notifications.

### 3.4 Triggering: when a result is produced

There are **two trigger mechanisms**, which can be used **alone or combined**:

1. **Source-triggered, with a coalescing delay.**
   - **Delay = 0**: produce a result **immediately** on every source record (the natural choice for a
     single source).
   - **Delay > 0**: the delay is a real-time wait for *related* records from the other sources to
     also arrive, so that one logical capture spread across several sources produces one result. When
     a source record arrives, the calculation waits a short quiet window; further records arriving
     during the window may fold into the **same** pending computation; when the window goes quiet, it
     computes **once**. This prevents a burst of near-simultaneous updates across several sources
     (which arrive with small acquisition delays) from each producing a separate result. The window
     is a "debounce": each new record within it restarts the quiet countdown.

     Folding is governed by the records' **timestamps**, not only by when they arrive. Two records are
     combined only when their **recorded times** are also within the delay of each other. This matters
     when sources have been offline and then deliver a backlog of queued records nearly at once: such a
     batch can span many capture intervals, and the calculation must **not** collapse the whole batch
     into a single result just because it all arrived together. Instead it splits the records into
     groups by their recorded times (each group within the delay) and produces a **separate result per
     group** - the same timestamp-based debounce that the replay and `Recalculate` paths use when they
     read all records at once. So the real-time timer only decides *when* to evaluate; the record
     timestamps decide *what* is combined.

2. **Timer-triggered**, at a fixed interval, independent of whether any source changed. The library
   runs **no timer of its own** for this; the **host drives it** by calling the calculation's `Tick`
   method (below) when its own scheduler fires.

A calculation may use source triggering, timer triggering, both, or neither. **None is required**,
but using none yields no output. The choice of triggers, together with the sources, determines what
destination type is allowed (see 4.1).

The three settings - whether source triggering is on, the coalescing delay, and the timer interval -
are grouped into a single **`CalculationTriggerConfig`** value, mirroring the way a series groups its
settings in `TimeSeriesConfig`. The host passes one such config to the constructor and to the
validation method (3.9). The config can validate its own internal consistency (non-negative
durations; a coalescing delay only alongside source triggering), but it has no knowledge of the
sources or destination, so the destination-compatibility checks stay with each calculation kind.

**The host drives all clock-based behaviour: the `Tick` method.** The library owns no timers. To
produce timer-triggered results (and, for the duration calculation, to re-evaluate time-dependent
conditions and refresh its live running value), the host calls **`Tick(currentTime)`** on the
calculation whenever its own scheduler fires. This mirrors the aggregators' `FinishInterval`/`Tick`:
it keeps timer management, wall-clock alignment and the associated threading in the host (where an
existing aligned timer can be reused), and it lets the host serialise these calls with its data
ingestion as it sees fit. `Tick` takes the current time as a parameter rather than reading the clock,
so it stays host-controlled and testable. Semantics ("advance the calculation to `currentTime`"):

- **Value calculation** with a configured timer interval: produce results at each interval-aligned tick
  from the last produced one up to `currentTime`, reconstructing each by carry-forward - the same
  multi-interval fill the aggregators' `FinishInterval` performs. The calculation floors `currentTime`
  to its configured interval, so results land on the grid regardless of the exact moment the host calls.
- **Continuous duration calculation**: re-evaluate the condition as of `currentTime` (catching a
  time-dependent transition that no source change would signal) and refresh the live running value.

The configured timer interval still exists purely as a description of the intended cadence - it defines
the result grid, what a Fixed destination is validated against (4.1), and what back-fill replays - but
it is not a live timer. The host may wire `Tick` to a regular aligned timer, to the duration rule's own
precise "longer than X" timer, or to any other event.

### 3.5 Result timestamps

| Trigger situation | The result is stamped at |
|---|---|
| Source-triggered, delay = 0 | the triggering source record's time |
| Source-triggered, delay > 0 (coalesced) | the **latest** of the participating source records' times |
| Timer-triggered (host `Tick`) | the **interval-aligned tick** time (the host-provided `currentTime` floored to the configured interval) |

Stamping a timer result at its aligned tick (rather than the slightly-later real moment the host called
`Tick`) is exactly what lets a timer-triggered calculation write into a fixed-grid destination.

### 3.6 The "current value" cache (an optimization)

For efficiency, a calculation keeps the latest value of each source in memory. The rule for updating
this cache:

- a record with a **later** timestamp advances the current value;
- a record with the **same** timestamp **replaces** it (this is normal: an aggregation source keeps
  refining the same timestamp, marked *Provisional*, until its interval is finished);
- a record with an **earlier** timestamp does **not** lower the current value; instead it is handled
  as a late arrival (see 3.7).

This cache is only valid for the newest forward moment. To recompute any **past** moment, the
calculation reconstructs the inputs by reading the series (3.3), never by reusing the cache.

At start-up the cache is seeded from each source's latest existing record, so a freshly created
calculation does not begin blank when data already exists.

### 3.7 Out-of-order and late corrections

A record may physically arrive carrying a timestamp **earlier** than results already produced. A
common case: an aggregation that is used as a source re-reports a corrected past interval after some
faulty underlying data was deleted.

When this happens, the calculation **automatically recomputes the destination from that timestamp
forward**, reconstructing each affected moment's inputs from **all** sources (3.3) and replaying the
triggers - reproducing the result as if everything had arrived in order. This is the same behaviour
the aggregators have when older records update earlier intervals. It is part of normal live
processing; it is **not** the same as the `Recalculate` method (3.9).

### 3.8 Start-up and back-fill

On start-up the calculation behaves like an aggregator:

- **Start point**: the earliest time at which **every** source already has a value (the latest of all
  the sources' first-record times). Before that point an input is missing, so nothing is produced. A
  zero-source calculation has no such constraint and is driven purely by the host's `Tick` calls.
- **Horizon**: nothing older than the destination would retain is generated. Back-fill runs from
  *(start point or "now minus the destination's length", whichever is later)* forward.
- **Empty destination**: replay the past to **regenerate** results, faithfully reproducing the
  trigger timeline - including coalescing delays (records whose timestamps fall within the delay
  window produce one result for the last of them) and **past timer ticks**.
- **Non-empty destination** (a normal restart): **resume**. Seed the current values from each
  source's latest record, re-evaluate only the latest still-*Provisional* result if present, then go
  live. Already-written completed results are **not** regenerated.

As with aggregators, editing source records **while the calculation is disconnected is unsupported**;
the repair tool for that is `Recalculate`.

### 3.9 Editing a calculation, validation, and `Recalculate`

A calculation is **immutable after it is created**. Because the set of sources is implied by the
chosen instruction, changing the instruction may also change the sources, so any change is made by
**disposing and recreating** the calculation (exactly how aggregators are handled today). There are
no setters and no in-place patching.

To let a host check a proposed edit **before** committing it, each calculation kind provides a
**static validation method** that takes the constructor's **structural** parameters and runs the
**same structural checks**, but touches no data and builds nothing. It **returns a result** (success,
plus a human-readable message on failure) rather than throwing, because validating a user's edit is a
normal, expected branch. The constructor performs the same checks internally and throws if they
fail. The validation cannot inspect the instruction's formula (it is opaque); it validates the
structural parameters the host derived from it (declared sources, triggers, destination
compatibility).

The **instruction** and the **logger** are therefore constructor-only and are **not** validation
parameters: the instruction is opaque, so its only requirement is to be present - a constructor
precondition (a null instruction throws), not a structural choice the validation reports on - and the
logger plays no part in validation. So the validation signature is the constructor's minus those two.

The validation **stays per kind** and cannot be folded onto the shared `CalculationTriggerConfig`
(3.4): although the config validates its own trigger-internal consistency, the full check also
depends on the **sources** and the **destination** (the fixed-vs-flexible and grid rules of 4.1) and
**differs between the two kinds** - a value calculation permits a fixed or flexible destination,
while a continuous duration calculation requires a flexible one and a downtime threshold. So each
kind's static method composes the config's self-check with its own source/destination rules.

A recreated calculation does the **normal resume** (3.8). It is deliberately **unaware** that
existing destination records came from a different instruction or source set; that is expected. To
rewrite that history with the new logic, the host calls **`Recalculate(fromTime)`**, which (mirroring
the aggregators) suspends live triggering, clears destination records from that time forward (bounded
by the destination length), replays the trigger timeline with the **current** instruction, and
resumes. For severe cases the host may also delete older destination data separately.

### 3.10 Result quality flags

Because the instruction returns only a number, the **library derives the result's quality flags**
from the participating sources, using the same propagation rules as the aggregators:

- the **worst rating wins** (good < warning < error);
- **implausible**, **incomplete** and **provisional** are carried through (combined in);
- **Provisional**: the result is provisional whenever **any** source's value as of that time is still
  provisional; it keeps being recomputed at that timestamp as the sources settle, and loses
  provisional once they are all final;
- **Missing**: if **any** source's value is missing, there is no number to compute with, so the
  library marks the **result missing and does not call the instruction**. The instruction only runs
  when every source has a usable value.

### 3.11 Chaining and notification buffering

A calculation writes into an ordinary time series, so its output can itself be a source for another
calculation or an aggregator (and aggregations are expected inputs *into* calculations). To keep a
chain from emitting a flood of notifications:

- during its own back-fill and `Recalculate`, a calculation buffers its destination notifications and
  flushes once at the end;
- when an upstream source delivers a buffered batch of records, the calculation holds its own
  destination notifications until the batch ends, while still processing every record in the batch;
- with several sources, it keeps its destination buffered while **any** source still has a batch open
  and flushes only when the **last** one closes. It tracks this by the **set of sources currently in a
  batch** (keyed by source identity), not a bare counter, so a repeated or unmatched bracket event
  cannot push a count negative or leave it stuck.

The bracket events are reliably paired: the series always raises "batch end" (from a `finally`) for
every "batch start", and a source's batches do not nest, so for a continuously subscribed calculation
the tracking stays balanced. The two situations that could still desync it are (a) subscribing to or
unsubscribing from a source **in the middle of a batch**, and (b) concurrent batches from different
sources on different threads. The calculation avoids both by guarding the set under its lock and by
changing source subscriptions only **outside** of batches - the same discipline the aggregators use
when they suspend and restore their source subscription during `Recalculate`.

### 3.12 Instruction failures

The instruction is host code, so it may fail. The library treats three situations **uniformly as "no
usable result"**: the instruction **throws**, returns **not-a-number**, or returns **infinity**.

- For a value calculation this is the "nothing" path: no record is written (and on a recompute, an
  existing record at that time is deleted).
- For a continuous duration calculation it counts as **unknown** (6.2), never mistaken for "true".
- A single failed evaluation **never crashes** live processing or a back-fill.

The failure is reported to the host through an **optional logger** (`ILogger`) supplied when the
calculation is created, at **warning** level (the situation is handled cleanly). If no logger is
supplied, failures are silent; the host is then expected to validate its own formulas and not leak
any exceptions or return invalid values.

### 3.13 Timing and ordering (important caveats)

Records never physically appear at the exact instant their timestamp indicates. A timer-acquired
source stamps a value with the moment it was read, so a "every minute" source that takes a second to
query usually arrives a second or two past the minute. Aggregators writing to a fixed grid produce
aligned timestamps but also need time to compute and propagate.

Consequences:

- **Source-triggered** calculations are inherently consistent: the trigger fires *because* the value
  arrived, so the inputs are up to date.
- **Timer-triggered** calculations compute from whatever has arrived **so far**; they do **not** wait
  for or poll for a value still in flight for that instant. A timer may therefore legitimately compute
  from a slightly stale snapshot.
- Combining source and timer triggers is only sensible when the timer interval is clearly **different**
  from the source cadence. A **shorter** timer re-emits more often than the sources change (useful
  when the rule also depends on source-independent factors such as astronomy/solar data, whose value
  differs from tick to tick). A timer **about equal** to the source interval just produces
  nondeterministic races. A **longer** timer has no obvious use.

### 3.14 Time zones

Calculations follow the library's existing time-zone convention (the `AdaptTimeZone` behaviour of the
series): they work in universal time internally and accept either universal or series-local times at
the boundary, exactly like the aggregators. There is nothing calculation-specific here.

## 4. Value calculation (`ValueCalculation`)

A value calculation produces a new **value** for each result moment: it reconstructs every source's
value as of the target time, calls the instruction, and writes the returned number.

### 4.1 Which destination type is allowed

- A **flexible** time series (`FileFlexibleTimeSeries`) is **always** a valid destination. It can hold
  a value at any timestamp. A host that wants to keep the freedom to change the calculation later
  (without having to convert the destination) may simply always choose a flexible destination.
- A **fixed** time series (`FixedTimeSeries`) is a **permitted optimization**, allowed only when every
  trigger moment is guaranteed to land on one regular grid. That holds when:
  - the triggering is grid-aligned - i.e. **timer-only**, **all sources fixed**, or **fixed sources
    plus a timer** - **and**
  - all participating intervals are **mutually divisible** (each is a whole-number multiple of the
    finest one). The participating intervals are the fixed sources' intervals plus the timer interval,
    if any.
- The **destination grid must equal the finest participating interval** ("shortest common interval").
  It must not be **coarser** (two results would land in the same slot, blurring which source times the
  slot represents) and not **finer** (slots would be skipped). The library validates this and rejects a
  mismatch.
- If any two participating intervals are not mutually divisible, a fixed destination is not allowed and
  the destination must be flexible.

### 4.2 Output

- The result is a **single number**. If the instruction returns "nothing" (including an instruction
  failure, 3.12), **no record is written**; during a recompute, a slot that now returns "nothing" has
  its existing record **deleted**.
- A **missing** source value is handled differently from "nothing": it does **not** delete. As 3.10
  states, any missing source makes the result **missing**, so a *Missing*-rated record is written (and
  on a recompute it overwrites whatever value was at that slot before). Only "nothing"/failure removes
  a record.
- **Missing runs are written once.** Consecutive result moments that are all missing write only the
  **first** of them; the record marks the moment the run began and a reader carries it forward until
  the next record. A run ends as soon as a result moment produces anything else (a value, "nothing",
  or an absent input), so the next missing run writes its own record. This matters because a run
  lasts until a source delivers again, which can be days of ticks: writing each one would add a
  record per tick that repeats what the first already says.
- A **catch-up range** (3.8) that contains **no source record** reconstructs the same inputs at every
  tick in it. If those inputs are missing the instruction never runs (3.10), so every tick in the
  range would yield the same missing result and the range is evaluated **once** instead of being
  walked interval by interval. A range whose inputs are usable is still walked, because the
  instruction also sees the target time and may depend on it. This keeps a restart after a long quiet
  period independent of how far back the last written result lies.
- A value calculation does **not** produce a separate minimum/maximum range. A single-number record is
  written; a destination configured with minimum/maximum simply stores the same value for all three,
  and a destination without that support discards them.

## 5. Continuous duration calculation (`ContinuousDurationCalculation`)

This calculation does not transform values into values; it measures **how long a condition stays
continuously true**, in seconds. It is a separate component, usable on its own.

It is different from the existing `DurationAggregator`: the aggregator measures the fraction of each
**fixed interval** spent in a value range, whereas this calculation measures the **uninterrupted,
continuous** length of a true stretch, independent of any interval grid.

### 5.1 The condition and the episode

At each trigger moment the calculation reconstructs the inputs (3.3) and calls the instruction. The
returned number is read as a condition: **zero = false, non-zero finite = true** (and "nothing"/failure =
**unknown**, see 6.2). Because the inputs are step functions, the condition only changes when a source
changes or, if the rule uses time, at a timer tick.

- A **false-to-true** change starts an **episode** and sets the baseline time `T_true`.
- A **true-to-false** change ends the episode at `T_false`.
- On the ending change, **exactly one record is written**, with value = `(T_false - T_true)` in
  seconds. Nothing is persisted while the condition stays true (apart from the live provisional
  signal, 5.4).

### 5.2 Destination

The destination must be a **flexible** time series. Episodes have arbitrary lengths and end at
arbitrary times, so a fixed grid does not apply. The fixed-vs-flexible rules of 4.1 do not apply here.

### 5.3 Where the completed record is stamped

The completed-episode record is **stamped at its end, `T_false`** (when the duration is actually
known). The reading is "how long it **has** been true" - a settled, backward-looking measurement, not
a prediction. Stamping at the end is also the safer anchor: the start can be long ago and could even
fall outside a short retention window.

### 5.4 The live running value (provisional, not stored)

While an episode is open it is useful for the host to see the **running** length (for automation such
as "alert when the door has been open longer than one minute"). This running value is a **live
snapshot** and is **never written to the destination file**.

- When an episode **starts**, a provisional running value of **0** is emitted at `T_true`, telling the
  host "the clock starts now". The host can read this to learn the baseline and arm its own precise
  timer for any "longer than X" rule.
- On subsequent triggers (source records or timer ticks) while the condition stays true, the running
  value is re-emitted with the grown number; each new emission first **revokes** the previous one.
- When the episode **ends**, the last running value is revoked and the **stored** record is written.

How this is delivered without persisting it is described in 7.1. The host consumes a **single
channel** - the destination series - where provisional values appear and are revoked live, and final
records persist.

The library does **not** try to fire exactly at a "longer than X" threshold: a regular timer is
wall-clock aligned, not aligned to the episode start, so hitting a one-minute threshold on time would
need very frequent ticks (too much overhead). Instead the running value carries the elapsed seconds,
from which the host derives the baseline and sets its **own** precise timer. Provisional refreshes
happen on source updates and on the host's `Tick` calls; exact threshold timing is the host's
responsibility - and the host may simply call `Tick` from that precise timer, so every refresh and
finalization follows the same path.

### 5.5 Triggers here

The triggers are the **same** as for value calculations (source with coalescing delay, and/or timer;
none required). Two points are specific to this kind:

- The **coalescing delay is a correctness feature, not just noise reduction.** When the condition
  compares two sources that logically belong together, evaluating between their updates (one fresh,
  one stale) can momentarily read false and **wrongly interrupt an episode, destroying the measured
  time**. The delay holds evaluation until the burst settles so the comparison is coherent.
- A **timer is still useful**: if the rule uses time (e.g. "door open **and** after sunset"), the
  condition can change with no source change, and only a host `Tick` catches that. A `Tick` here
  **never stores a value by itself**; it re-evaluates and then either finalizes (just turned false) or
  refreshes the running value (just turned or still true).

### 5.6 Quality flags here

This calculation deals in **times, not values**, so it ignores source **ratings**, **missing** and
**implausible** entirely (like the non-value aggregators). It uses only two flags:

- **Incomplete** on a stored record whose episode was interrupted by an unknown condition (6.2) or
  whose true start could not be determined (5.7);
- **Provisional** on the live running values and on the restart checkpoint (5.7).

### 5.7 Start-up, restart and checkpoint

Calculations stay connected for the whole application lifetime, and the source data is owned by the
host, so **nothing happens during downtime** and the source data after a restart is the same as
before shutdown. The restart job is therefore to **resume cheaply**, not to recover missed events,
and to avoid replaying a long history on every start-up.

**At clean shutdown** (which happens in `Dispose`), the calculation revokes the live running value and
writes **one persistent checkpoint** record at the shutdown time: it is a normal running value but
**persisted**, carrying the **Provisional** flag to mark "this is not the end of a duration". Its value
is the **current running seconds** (zero or more) if an episode is open, or **-1** to record that the
condition was **false**.

**At start-up**, the calculation looks at the latest destination record:

| Latest record | Condition | Action |
|---|---|---|
| A checkpoint | downtime <= X | **Resume** from it (running >= 0: keep counting from that value; -1: stay idle), then **delete** the checkpoint once normal operation begins. |
| A checkpoint | downtime > X | The gap is unknown: **replace the checkpoint with a final record marked Incomplete** (running value: end the episode at the checkpoint time with that many seconds; -1: nothing to finalize, just delete), then go live fresh. |
| Not a checkpoint (a final record) | - | **Resume from the last record** and go live; no reconstruction. If the condition is already true on the first live evaluation, the new episode is marked **Incomplete** (its real start is unknown). |
| None (empty destination) | - | **Reconstruct from the beginning**, bounded by the destination length: back-fill finals for completed episodes and set the open episode. |

A crash never reaches `Dispose`, so it leaves **no checkpoint**; the latest record is then a final and
start-up routes to "resume from the last record". The open episode at crash time is lost (accepted).

**`X`** is a required configuration value: the longest downtime (for an app restart) that is still
treated as continuous. If the downtime is no longer than the source's sampling gap, no interrupting
record could have occurred anyway, so counting simply continues. `X` is **not** auto-derived from
the source (out of scope); the host must specify it, and a user interface may suggest one minute as
a default.

> **Implementation note (how "downtime" is measured - not mandatory).** The library never reads the
> wall clock; it measures downtime as `InitializationTime - checkpointTime`, both host-supplied times,
> so the behaviour stays deterministic and testable. In this implementation:
>
> - The checkpoint is stamped at the moment the calculation has **advanced to** (its data-derived
>   "now": the latest source record or host `Tick` time), not a separate wall-clock instant. To make
>   the downtime a real "how long was the app asleep" measure, the host advances the calculation to the
>   current time **before** `Dispose` (e.g. calls `Tick(now)`) so the checkpoint captures the shutdown
>   moment, and sets an optional **`InitializationTime`** (the current time) before `Initialize` at
>   start-up.
> - Because the checkpoint's running-seconds value is measured up to the *same* moment its timestamp
>   records, a single checkpoint record carries both facts: the downtime reference (its time) and the
>   exact episode start (`checkpointTime - value`). No second timestamp is needed, and this also works
>   for time-only rules that have no source to anchor to.
> - If the host does not supply `InitializationTime`, downtime is measured against the **latest source
>   record** instead - still deterministic, but a long idle downtime with unchanged source data is then
>   treated as continuous, and the `downtime > X` row is only reached when new source data spanning more
>   than `X` appears (e.g. a delivered backlog). Under the "nothing happens during downtime" premise
>   above, the two measures coincide.

**First-observed-true edge.** During any reconstruction, if the **earliest** readable condition is
already true, the real start predates the available data. The episode starts at the first observed
moment but its running values and final record are marked **Incomplete**, because the true duration may
be longer than reported.

## 6. Behaviour of missing and unknown inputs

### 6.1 Value calculation

If any source value is missing, the result is **missing** and the instruction is not called (3.10).

### 6.2 Continuous duration calculation

The condition has **three** states: **true** (non-zero finite), **false** (zero), and **unknown** (a source
is missing, or the instruction returned "nothing"/failed). Anything that is not reliably true counts
as not-true.

| Current state | Change | Action |
|---|---|---|
| Episode open (true since `T_true`) | to **false** | Finalize at `T_false`: store `(T_false - T_true)` seconds, no extra flag. End episode. |
| Episode open | to **unknown** | Finalize at the moment it became unknown: store the seconds so far, **marked Incomplete** (the true period may have been longer). End episode. |
| No episode | to **true** | Start an episode, emit running value 0. |
| No episode | to **false** or **unknown** | Do nothing. |

So an unknown condition breaks continuity and finalizes the measured part as incomplete; a later
return to a known-true condition starts a fresh episode.

## 7. New supporting capability and dependencies

### 7.1 Non-persisting record emission ("processing flags")

Delivering the live running value (5.4) requires emitting a record **through the destination series**
(so the host has one consumption channel) **without writing it to the file**. Today, adding a record
always writes it. This feature therefore depends on a small, **isolated addition to the storage
layer**:

- An optional **"processing flags"** parameter on the series' add/update operation, **separate** from
  the record's own quality flags. Its only value for now is **"do not persist"**.
- A "do not persist" record is validated and **raises the normal "record added" notification** (and
  participates in buffering), but is **not written to disk**.

The duration calculation emits each running value as a **Provisional** record with the "do not
persist" processing flag, and revokes the previous one with a "do not persist" empty record at its
time. Revoking records is already a familiar pattern in the host (its missing-detection emits a
timed-out *missing* record and removes it again if a late record arrives).

This capability is a **precondition** for the duration calculation. It is also expected to be useful
later for a planned **de-noising** feature that passes raw data through a series while skipping the
storage of records that do not add value. Minor live-versus-stored inconsistency for such transient
records is accepted.

### 7.2 Logging

An optional `ILogger` (from `Microsoft.Extensions.Logging.Abstractions`, already referenced by the
library) is accepted at construction and used at warning level to report instruction failures (3.12).

## 8. Open questions and future work

- **Provisional finalization across sources of different interval lengths.** The provisional state of
  a result at time T should reflect whether all inputs reconstructed as of T are final, and this falls
  out of recomputing T when a source finalizes it. Where this needs more thought is when sources are
  aggregations of **different** intervals (e.g. an hourly source combined with a 15-minute source):
  the timeline and the "is every input final as of T" question get fiddlier, and any caching shortcut
  (tracking a latest-final value separately from the latest value) gets risky. Averages of varying
  intervals might still be combinable; counts and sums generally are not, so a briefly "jumping"
  provisional flag would be the least of the concerns. **Left unspecified for now.**
- **Extending the duration start-search before the destination length.** This specification bounds reconstruction
  by the destination length, and if the earliest readable data is already true it only flags the
  episode *Incomplete*. A future version could extend the search to data **earlier than the
  destination length** (as far as still available) to find the real episode start. **Out of scope here.**

## 9. Glossary

- **Source / destination series** - the input(s) a calculation reads and the single output it writes.
- **Instruction** - the host-supplied rule that turns a snapshot of source values (and the target
  time) into one number, or "nothing".
- **Carry-forward** - a source holds its last value until it next changes; its value "as of T" is its
  most recent record at or before T.
- **Trigger** - what causes a result to be produced: a source record (optionally after a coalescing
  delay) and/or a fixed-interval timer (or other host event).
- **Coalescing delay** - a short quiet window that merges a burst of near-simultaneous source updates
  into a single computation.
- **Provisional** (from `TimeValueFlags`) - a value that may still change because its inputs are not final yet; for the
  duration calculation, also the live running value and the restart checkpoint.
- **Incomplete** (from `TimeValueFlags`) - a result whose inputs were partly missing/excluded, or (duration) whose episode was
  interrupted or whose start is unknown.
- **Episode** - one continuous stretch during which the duration calculation's condition stays true,
  from `T_true` to `T_false`.
- **Checkpoint** - the single persisted record written at clean shutdown so the duration calculation
  can resume cheaply.
- **Recalculate** - a host-invoked rewrite of past destination data with the current instruction and possibly corrected source data.
