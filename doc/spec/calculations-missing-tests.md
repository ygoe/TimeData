# Calculations: deferred test cases

> Companion to `calculations-feature-spec.md`. The first round of TDD tests
> (`Unclassified.TimeData.UnitTests/Calculations/`) covers the *core + validation* behaviour. The
> cases below were intentionally left out of that round and should be added when the feature is
> filled out. Section references point into the feature spec.

## Buffering / chaining (§3.11)

- [ ] A calculation holds its destination notifications while an upstream source delivers a buffered
      batch, and flushes once when the batch ends (single source).
- [ ] With several sources, the destination stays buffered while **any** source has a batch open and
      flushes only when the **last** one closes; tracking is by the set of sources in a batch, not a
      counter (a repeated/unmatched bracket cannot push it negative or leave it stuck).
- [ ] Source subscriptions are changed only **outside** of batches, so subscribing/unsubscribing
      mid-batch cannot desynchronise the batch tracking.
- [ ] During its own back-fill and `Recalculate`, the calculation buffers destination notifications
      and flushes once at the end.

## Coalescing depth (§3.4, §3.13)

- [ ] The quiet countdown restarts on each new record that arrives within the window (true debounce),
      verified live with several staggered arrivals.
- [ ] Folding across three or more sources within one window produces a single result at the latest
      participating recorded time.
- [ ] Combined source + timer triggers: a clearly shorter timer re-emits between source changes;
      document/guard the about-equal (nondeterministic race) and longer (no use) combinations.

## Horizon and Recalculate bounds (§3.8, §3.9)

- [ ] Back-fill generates nothing older than the destination would retain (start = max(start point,
      now − destination length)) for both kinds.
- [ ] `Recalculate(fromTime)` is bounded by the destination length, and the severe-case manual
      deletion of older destination data is honoured.

## Value calculation: fixed-destination grid (§4.1)

- [ ] Back-fill onto a **fixed** destination on the grid (the fixed-destination optimisation),
      including replaying past timer ticks onto aligned slots. (The carry-forward tick-replay
      machinery itself is already covered against a flexible destination in `ValueCalculationTickShould`.)

## Out-of-order depth (§3.7, §8)

- [ ] Provisional results re-settle at the same timestamp as a source finalises that moment (the
      Provisional flag is dropped once every input as of T is final).
- [ ] The fiddly case of sources that are aggregations of **different** interval lengths combined in
      one calculation (left unspecified in §8) — revisit once the spec settles it.

## Quality flags depth (§3.10)

- [ ] Combined Incomplete + Provisional + rating propagation across sources of **different** interval
      lengths.

## Continuous duration: restart table — wall-clock-dependent rows (§5.7)

These depend on the real downtime between shutdown and restart and on the internal shutdown clock, so
they need an injectable/controllable clock to be deterministic.

- [ ] Checkpoint + downtime ≤ X ⇒ resume the open episode from the checkpoint value, then delete the
      checkpoint once live (running ≥ 0 keeps counting; −1 stays idle).
- [ ] Checkpoint + downtime > X ⇒ replace the checkpoint with a final record marked Incomplete
      (running value: end the episode at the checkpoint time; −1: just delete), then go live fresh.
- [ ] Exact running-seconds value stored in the open-episode checkpoint.
- [ ] Reconstruct **multiple** completed episodes plus the trailing open episode from an empty
      destination.
- [ ] Extend the start search before the destination length to find the real episode start (§8.2,
      out of scope in the current spec).

## Time zones (§3.14)

- [ ] Local vs UTC times accepted at the boundary (the `AdaptTimeZone` behaviour) for sources,
      destination, `Tick`, and `Recalculate`.

## Continuous duration: precise threshold timing (§5.4)

- [ ] The host wiring `Tick` to its own precise "longer than X" timer refreshes the running value and
      finalises through the same path (illustrative host-integration test).
