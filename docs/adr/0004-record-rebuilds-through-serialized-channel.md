---
reaches: hidden-invariant
---
# 0004. Record-slot rebuilds go through the serialized channel

**Date:** 2026-12-14
**Status:** Accepted

## Context
Record computation moved to a background channel with a single reader to prevent races between concurrent attempts (commit bf780ab). The ban path and the participant-removal path still rebuilt slots synchronously, outside the channel, so they could run concurrently with the worker. Nothing in the compiler, an analyzer or a test stops a new caller from calling the rebuild directly.

## Decision
Every record-slot rebuild triggered by an attempt, a ban, a participant removal or any later results change writes `SlotKey`s to `RecordComputationChannel`; the single-reader worker performs the rebuild. The one exception is `BackfillRecordsJob`'s full rebuild. Producers that delete rows (participant removal) delete inside their transaction, commit, then write the captured slots. The worker's rebuild and such a delete both hold `RecordWriteLock` (a transaction-owned SQL Server application lock) while they read attempts and write or delete record rows, so a rebuild cannot insert a record for an attempt a concurrent removal is deleting; the removal captures its slots from the records it deletes under that lock. The backfill, which stays outside the channel, holds the same lock for each group of weight class and equipment while it reads attempts and writes records, so it cannot write a record from an attempt that was corrected or deleted in the meantime. Rejected: synchronous rebuild inside the caller's transaction (reintroduces the race); per-caller choice (current state).

## Consequences
Record rows converge after the worker drains, so tests wait on `WaitUntilDrainedAsync` before asserting records. A crash between commit and channel write loses the rebuild until the backfill job runs. Reversing the decision means changing the channel, the worker and every producer.
