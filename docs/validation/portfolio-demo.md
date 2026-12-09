# Retained portfolio demo — PASS

Validated on 2026-12-09 (Asia/Kolkata). The account, companion, conversation,
messages, jobs and vectors below are retained for the owner to try.
Credentials were handed to the owner privately and are not stored in this repository.

## Inspectable records

- Companion: **Avery Portfolio Demo**
- User ID: `212120be-8b79-4aea-bad2-c9c7e06ceb0a`
- Companion ID: `e1c908a9-be54-48fc-8505-9ff880be0d94`
- Conversation ID: `503cef53-d298-461d-b1bc-ad8f42fe1c46`

## Verified behavior

- Registered a fresh account and created its companion through the real API.
- Sent 20 actual chat turns: 10 normal and 10 streaming, with every SSE response
  consumed through its done event. This produced 40 messages: 20 user and 20 assistant.
  No messages were inserted directly into SQL to manufacture this history.
- All 40 SQL indexing jobs completed; none failed. Retrieved all 40 Qdrant points
  and checked their message IDs, owner/conversation payload and 768-dimensional vectors.
- Browser login succeeded; the companion list and saved conversation rendered.
- Fresh login and token refresh succeeded. Unauthenticated requests, an incorrect
  password and an invalid companion creation request were rejected.
- A separate synthetic account could neither read nor append to this conversation
  and did not see this companion in its list. That account was also retained.
- Automated suite: **27 passed, 0 failed, 0 skipped**, including SQL Server GUID-tie
  ordering. Frontend production build and lint passed.

## Long-history recall evidence

The first user message contained two random facts. After 18 turns (36 messages),
both facts were outside the latest 19 messages. The next normal query asked for
one fact and the next streaming query asked for the other, so the normal answer
could not supply the streaming query's fact through recent history.

| Route | Recalled value and actual answer | Same input without recalled snippets |
|---|---|---|
| Normal | `harbor-9d4788cf` | `UNKNOWN` |
| Streaming | `orchid-60be2ca4` | `UNKNOWN` |

A temporary localhost forwarding proxy inspected the actual requests to local
Ollama. Both inputs contained exactly one persona, three recalled snippets including
the original fact, the correct recent 19 in order, and the current query once.
Each no-recall control retained the same persona, recent history and current query.
All inference used local Ollama; the temporary proxy was removed afterward.
The regular API was restarted with its saved configuration. Health, a fresh login
and retrieval of all 40 persisted messages passed again after restart.

## Limits and observations

This validates the listed flows, not every possible failure or production load.
No deletion test was run on these retained records. Current recall is scoped to
the same conversation. At demo time the worker slept five seconds after each job;
the later backlog improvement removed that wait while due jobs exist. These short
local chat turns are not a latency benchmark.

See [deletion validation](memory-deletion.md) for the subsequent durable cleanup work,
and [remaining work](../memory-status.md) for worker
crash/concurrency safety, retrieval quality/token bounds and operational monitoring.
