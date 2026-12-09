# Durable memory deletion — validation and design

Validated 2026-12-09 (Asia/Kolkata).

## Behavior

Conversation deletion creates a `MemoryDeletionJobs` record and deletes the SQL
conversation in the same `SaveChanges` transaction. Companion deletion does this
for every child conversation. The record has no foreign keys, so cascading SQL
deletes cannot remove the cleanup instruction. It captures the collection name,
authenticated owner and conversation ID without storing message text.

The existing background worker checks due cleanup before indexing. Cleanup uses
both owner and conversation payload filters, without a model filter, removing all
embedding model versions in that collection. Qdrant uses `wait: true` and strong
write ordering. Repeated deletion is idempotent. A conditional SQL claim reserves
the job; only the matching, unexpired owner can acknowledge completion. Failures
retain the job, clear its lock and schedule capped exponential retry; cleanup does
not stop at the indexing attempt cap. Restarted workers recover due/expired jobs.

SQL deletion completes before asynchronous vector cleanup. During an outage,
vectors can remain physically stored until retry succeeds. Retrieval still verifies
candidate ownership and existence in SQL before passing any message to the model.

## Index/delete race protection and trade-off

After claiming an indexing job, the worker reads the source message and conversation
inside a SQL Server `REPEATABLE READ` transaction. It holds those read locks through
the awaited Qdrant upsert and job completion. A concurrent cascade delete must wait.
Once indexing commits, deletion and its cleanup outbox can commit; cleanup therefore
runs after that upsert. If SQL deletion wins first, indexing cannot load a source row
and cannot upsert it. SQLite tests use serializable transactions; concurrency guarantees
were tested on SQL Server itself.

This intentionally holds a SQL connection/transaction during external indexing.
Deletion can wait or hit SQL's command timeout; callers may need retry. Processing
has a configured timeout shorter than its ownership lock. This is not a distributed
ACID transaction: process death and ambiguous remote write acknowledgments still need
fault-injection/reconciliation evaluation. Multi-worker load/deadlock behavior and
cleanup fairness remain on the hardening list.

There is currently no standalone message/account deletion endpoint. A future endpoint
must enqueue corresponding cleanup too. A future embedding collection migration must
also define cleanup across retired collections; a job targets its captured collection.

## Automated verification

Full suite: **37 passed, 0 failed, 0 skipped**.

- Conversation and companion cascade deletion queue the correct independent cleanup.
- Unauthorized callers create no job and delete nothing.
- A forced SQL deletion failure rolls back cleanup enqueue and preserves SQL data.
- A simulated external cleanup failure retries beyond the indexing cap, survives a
  worker restart and then completes, without indexing deleted source messages.
- A replaced cleanup owner cannot acknowledge the replacement owner's job.
- Real SQL Server tests pause an external upsert and concurrently delete either the
  conversation or companion. Deletion waits, then cleanup removes the resulting point.
  Tests use disposable databases and fake external writes, not the portfolio account.

## Live API/SQL/Qdrant smoke test

Created a disposable companion with two real chat conversations (two points each).
Added one older-model point and a deliberately synthetic foreign-owner point to the
first conversation's ID for filter verification.

- Conversation DELETE returned 204; subsequent history GET returned 404.
- Its normal and older-model vectors disappeared; the foreign-owner point remained.
- The peer conversation's two vectors remained until companion deletion.
- Companion DELETE returned 204 and its remaining conversation vectors disappeared.
- SQL cleanup state: **2 jobs, 2 completed, 0 ownership locks remaining**.
- Removed only the deliberately orphaned synthetic foreign-owner fixture afterward.
- Retained portfolio demo verified unchanged: **40 SQL messages and 40 Qdrant points**.

Disposable inspection IDs (now deleted, not currently inspectable):

- Companion: `e227623f-f4f1-4cc2-8a07-9d0934e24144`
- Conversation: `dbf614be-8995-4890-ad8d-49e7bbc6e89d`
- Conversation: `94a05a5e-171f-4c18-9c11-838072ae6f76`

Migration `20261208212413_AddMemoryDeletionJobs` was applied to the local application
database without resetting existing data. See [remaining work](../memory-status.md).
