# Recalculate concurrency issue

> Technical-debt note, captured while designing the calculations feature. The problem is **pre-existing
> in the aggregators today** and would equally affect the planned calculations, which mirror the same
> `Recalculate` design. Tracked separately so the calculations spec can continue to describe the
> as-designed behaviour for now and this can be fixed on its own.

## Summary

`Recalculate(fromTime)` temporarily **unsubscribes** from its source series while it wipes and replays
the destination, then re-subscribes. In an asynchronous, multi-threaded host this can **silently drop
source records (and batch-control events)** that arrive during the operation, leaving the destination
inconsistent until the next `Recalculate`.

## How `Recalculate` works today

In `Aggregator.Recalculate` (`Unclassified.TimeData/Aggregations/Aggregator.cs`, ~lines 84-98):

1. remember whether currently subscribed, then `UnsubscribeFromSource()` (detaches `RecordAdded`,
   `BufferedRecordsStart`, `BufferedRecordsEnd`);
2. run `RecalculateCore(fromTime)` - clears destination records from `fromTime` onward and replays the
   source via `source.GetRange(fromTime, DateTime.MaxValue)`
   (`IntervalAggregator.RecalculateCore`, `MovingAggregator.RecalculateCore`);
3. `SubscribeToSource()` again in a `finally`.

Unsubscribing is **intentional isolation**: the replay rewrites destination records, and a live record
arriving mid-replay would corrupt the in-progress state. So staying naively subscribed during the
replay is not the answer either.

## The problem

### 1. The host is asynchronous and multi-threaded

Data acquisition runs independently of recalculation:

- **pull sources** are read on a timer, **push sources** arrive from a network connection;
- acquired data is written to the configured `TimeSeries` and processing continues from there;
- a user-requested `Recalculate` (this is a web application) runs on **its own thread** and does not
  stop unrelated activity.

So source writes **can and do happen concurrently** with a `Recalculate`. There is no implicit
serialization between ingestion and recalculation.

### 2. Records are dropped during the unsubscribe window

While `Recalculate` is detached, any `RecordAdded` raised by a source - and any `BufferedRecordsStart`
/ `BufferedRecordsEnd` batch-control events - are **not delivered at all**. They are not deferred;
they are missed. A missed record never reaches the live path, so its effect is absent from the
destination. A missed batch-start/end pair can also leave buffering state inconsistent.

### 3. A read-to-resubscribe race remains even without (2)

Even the read-then-resubscribe sequence has a gap: `RecalculateCore` **reads** all existing records,
**processes** them, and only then **re-subscribes**. A record written **between the read and the
re-subscribe** is missed. Series reads/writes and notifications carry no synchronization guarantees
relative to each other, so this race exists. Records usually arrive slowly enough not to hit it, but
with bad luck it can occur occasionally.

## What the actual invariant is

The relevant invariant is: *an aggregator/calculation must exist and be set up while source records are
added.* During `Recalculate` the component still **exists** but **chooses not to listen for a moment**.
That is the flaw: this is not a host misuse of the invariant, it is an inherent weakness of the
"unsubscribe during `Recalculate`" design under asynchronous ingestion.

(This is narrower than the stronger "the host must not write sources during `Recalculate`" reading. We
should not require the host to stall all ingestion for the duration of a potentially long replay.)

## Impact

- Missed live records during a `Recalculate` are **lost from the live path**; the destination stays
  wrong for those moments until another `Recalculate` is run.
- Missed batch-control events can desync the buffering/coordination state.
- Severity is probabilistic (timing-dependent) and worsens with longer replays (more window) and busier
  sources (more arrivals).
- Applies to all existing aggregators now, and to both calculation kinds once implemented.

## Proposed direction

Do **not** unsubscribe during `Recalculate`. Instead:

- keep the subscription active, but **hold incoming events back internally** (queue records and
  batch-control markers) for the duration of the replay, so they cannot interleave with and corrupt
  the wipe-and-replay;
- after the replay completes, and **before** returning to normal event handling, **resync**: replay the
  held events through the normal path (which already handles out-of-order arrivals by recomputing the
  affected range).

This closes both gaps: events are captured continuously (no detached window, no read-to-resubscribe
race) and merely deferred, and the number of held records should be very small, if any.

Points to work out when implementing:

- **Ordering**: held records may fall before or after the replayed range; applying them via the normal
  path after the replay handles this, since that path recomputes for out-of-order timestamps.
- **Batch-control events while held**: preserve or coalesce `BufferedRecordsStart`/`End` so the
  buffering state is consistent after the resync.
- **Isolation**: held events must be applied strictly after the replay's own destination writes, never
  interleaved.
- **Thread-safety**: the hold/resync must be properly locked, because ingestion and `Recalculate` run
  on different threads.

## Scope / status

Shared infrastructure concern, separate from the calculations feature. The calculations specification
continues to describe the current "suspend live triggering during `Recalculate`" behaviour; this issue
is to be addressed on its own, for the aggregators and the calculations together.
