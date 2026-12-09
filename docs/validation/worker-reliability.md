# Indexing attempt limits and ownership — verified

Validation date: 2026-12-09 (Asia/Kolkata).

## Behavior

- Every successful SQL claim increments `Attempts`; a crash or shutdown after a
  claim still consumes that attempt, even if no external write completed.
- Candidate selection and the conditional claim require `Attempts < MaxAttempts`.
  The claim also matches the selected attempt count, so a stale candidate cannot
  increment a newer attempt while using an old retry/backoff count.
- An unfinished, exhausted job becomes terminal only when its reservation is absent
  or expired. SQL atomically sets `FailedAt`, records `RetryLimitExceeded` and clears
  ownership without increasing attempts. This also handles legacy over-limit rows.
  Retirement does not wait for a future `NextAttemptAt` timestamp.
- An active final attempt can still finish normally. Completed/failed rows are untouched.
- Completion and caught-failure recording require the same unexpired ownership token.
- Deletion jobs remain separate: they retry indefinitely with capped delay.

## SQL Server regression results

**10 new cases passed; full suite: 47 passed, 0 failed, 0 skipped.**

1. Expired exhausted claim retires with zero external calls (at cap and legacy above cap).
2. An active final attempt is not retired by another worker and can complete.
3. Cancel a worker during its final external call, start a new worker, wait for
   reservation expiry and verify terminal state without a second indexing call.
4. An expired claim below the cap recovers and completes its last allowed attempt.
5. Two workers are synchronized after SQL candidate selection, before their atomic
   claims. Only one external call wins; the final attempt count stays at the cap.
6. A worker cannot complete or record failure after token replacement or lock expiry
   (four combinations); the replacement/expired state remains unchanged.

Tests create and drop only uniquely named `CompanionWorkerTests_...` databases.
Source rows, locking, claims and state changes use real SQL Server. External model/
vector writes are fake controlled tasks. No retained demo data is used or deleted.

## Limits

The restart regression cancels the hosted worker, not an OS process. Seeded abandoned
SQL claims represent persisted crash states. Forced process termination, network
partitions, ambiguous Qdrant acknowledgments, prolonged SQL lock waits and load still
need fault injection. These tests do not establish exactly-once external execution:
recoverable attempts can repeat an upsert, which remains idempotent by message ID.
A terminal SQL job does not prove that an ambiguous external write never happened.

No migration or configuration shape change is required. All workers sharing a queue
should use a consistent attempt policy. See [remaining work](../memory-status.md).
