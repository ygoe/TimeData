# Calculations: deferred test cases

> Companion to `calculations-feature-spec.md`. The first round of TDD tests
> (`Unclassified.TimeData.UnitTests/Calculations/`) covers the *core + validation* behaviour. The
> cases below were intentionally left out of that round and should be added when the feature is
> filled out. Section references point into the feature spec.

## Buffering / chaining (§3.11)

- [x] A calculation holds its destination notifications while an upstream source delivers a buffered
      batch, and flushes once when the batch ends (single source)
      (`ValueCalculationBufferingShould.HoldDestinationNotificationsUntilSourceBatchEnds`).
- [x] With several sources, the destination stays buffered while **any** source has a batch open and
      flushes only when the **last** one closes; tracking is by the set of sources in a batch, not a
      counter (a repeated/unmatched bracket cannot push it negative or leave it stuck)
      (`KeepDestinationBufferedUntilLastSourceBatchEnds`; the unmatched bracket end is covered by
      `NotLeaveDestinationBufferedAfterRecalculateDuringSourceBatch`). A repeated bracket start
      cannot be produced through the public series API.
- [x] Source subscriptions are changed only **outside** of batches, so subscribing/unsubscribing
      mid-batch cannot desynchronise the batch tracking
      (`NotLeaveDestinationBufferedAfterRecalculateDuringSourceBatch`).
- [x] During its own back-fill and `Recalculate`, the calculation buffers destination notifications
      and flushes once at the end (`FlushBackFillNotificationsOnce`, `FlushRecalculateNotificationsOnce`).

## Coalescing depth (§3.4, §3.13)

- [x] The quiet countdown restarts on each new record that arrives within the window (true debounce),
      verified live with several staggered arrivals
      (`ValueCalculationCoalescingShould.RestartQuietWindowOnEachRecordLive`).
- [x] Folding across three or more sources within one window produces a single result at the latest
      participating recorded time (`FoldRecordsOfThreeSourcesIntoOneResult`).
- [ ] Combined source + timer triggers: a clearly shorter timer re-emits between source changes
      (covered: `ValueCalculationTickShould.ReEmitBetweenSourceChangesWithShorterTimer`);
      document/guard the about-equal (nondeterministic race) and longer (no use) combinations. Open:
      the spec does not say whether these should be rejected, so there is no behaviour to test yet.

## Horizon and Recalculate bounds (§3.8, §3.9)

- [x] Back-fill generates nothing older than the destination would retain (start = max(start point,
      now − destination length)) for both kinds
      (`ValueCalculationInitializeShould.NotBackFillBeyondDestinationLength`,
      `ContinuousDurationCalculationStartupShould.NotReconstructBeyondDestinationLength`).
- [x] `Recalculate(fromTime)` is bounded by the destination length, and the severe-case manual
      deletion of older destination data is honoured
      (`ValueCalculationRecalculateShould.NotRewriteRecordsOlderThanDestinationLength`,
      `KeepOlderRecordsDeletedByHost`).

## Value calculation: fixed-destination grid (§4.1)

- [x] Back-fill onto a **fixed** destination on the grid (the fixed-destination optimisation),
      including replaying past timer ticks onto aligned slots
      (`ValueCalculationInitializeShould.BackFillFixedDestinationOnGrid`). (The carry-forward
      tick-replay machinery itself is already covered against a flexible destination in
      `ValueCalculationTickShould`.)

## Timer delay (`CalculationTriggerConfig.TimerDelay`)

The first round covers a timer-only value calculation: results shifted to `G + delay` on a
flexible destination, stamped on the grid `G` (and gated by the delay) on a fixed destination,
and the back-fill emission gate. Deferred:

- [ ] Combined **source + delayed timer** triggers where a source trigger and a timer tick share a
      grid point on a **fixed** destination: the two have the same stamp `G` but different evaluation
      times (`G` vs `G + delay`), so the exact ordering/dedup of the two evaluations is unspecified
      (a corner of the already-deferred combined source + timer family, §3.4/§3.13). Open: needs a
      spec decision first.
- [x] `ContinuousDurationCalculation` timer ticks are shifted by the delay in its
      reconstruct/recompute path (flexible destination, so evaluated and stamped at `G + delay`)
      (`ContinuousDurationCalculationStartupShould.ShiftReconstructedTimerTicksByDelay`).
- [x] Resume after restart with a delay: `lastTickTime` is recovered as `Floor(lastTime) + delay`
      from the stored stamp for both a fixed (`lastTime == G`) and a flexible (`lastTime == E`)
      destination, so the live grid continues without a duplicate or a gap
      (`ValueCalculationTimerDelayShould.ContinueShiftedGridAfterRestart`).

## Out-of-order depth (§3.7, §8)

- [x] Provisional results re-settle at the same timestamp as a source finalises that moment (the
      Provisional flag is dropped once every input as of T is final)
      (`ValueCalculationShould.DropProvisionalWhenSourceFinalizesSameMoment`).
- [ ] The fiddly case of sources that are aggregations of **different** interval lengths combined in
      one calculation (left unspecified in §8) — revisit once the spec settles it.

## Quality flags depth (§3.10)

- [x] Combined Incomplete + Provisional + rating propagation across sources of **different** interval
      lengths (`ValueCalculationShould.CombineFlagsOfSourcesWithDifferentIntervals`).

## Continuous duration: restart table — downtime-threshold rows (§5.7)

Originally deferred as "wall-clock-dependent". They are now **deterministic**: the host supplies the
current time via `ContinuousDurationCalculation.InitializationTime` (and advances the calculation with
`Tick(now)` before `Dispose`), so no real clock or sleep is needed. See the §5.7 implementation note.

- [x] Checkpoint + downtime ≤ X ⇒ resume the open episode and keep counting continuously through the
      sleep (`ResumeContinuouslyWhenWallClockDowntimeWithinThreshold`).
- [x] Checkpoint + downtime > X ⇒ finalize the open episode Incomplete at the shutdown moment and, if
      still true, reopen an Incomplete episode (`FinalizeIncompleteWhenWallClockDowntimeExceedsThreshold`).
- [x] The idle (−1) checkpoint sub-cases: downtime ≤ X stays idle (deletes the checkpoint); downtime > X
      just deletes it — in both, a currently-true condition then opens an Incomplete episode
      (`DeleteIdleCheckpointOnRestart`, `OpenIncompleteEpisodeAfterIdleCheckpointWhenConditionTrue`).
- [x] Exact running-seconds value stored in the open-episode checkpoint (the resume test covers it
      indirectly; add a direct assertion) (`StoreRunningSecondsInCheckpoint`).
- [x] Reconstruct **multiple** completed episodes plus the trailing open episode from an empty
      destination (`ReconstructSeveralEpisodesAndTrailingOpenEpisode`).
- [ ] Extend the start search before the destination length to find the real episode start (§8.2,
      out of scope in the current spec).

## Time zones (§3.14)

- [x] Local vs UTC times accepted at the boundary (the `AdaptTimeZone` behaviour) for sources,
      destination, `Tick`, and `Recalculate` (`ValueCalculationTimeZoneShould`).

## Continuous duration: precise threshold timing (§5.4)

- [x] The host wiring `Tick` to its own precise "longer than X" timer refreshes the running value and
      finalises through the same path (illustrative host-integration test)
      (`ContinuousDurationCalculationTickShould.RefreshAndFinalizeThroughHostThresholdTimer`).
