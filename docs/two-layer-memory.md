# Two-layer extracted memory

This is the implemented portfolio architecture, not a production-readiness certification.

## What changed

The recent transcript window remains newest 19 previous non-system messages selected in SQL
(`CreatedAt DESC, Id DESC`), reversed, plus the current user turn once and the persona once.
A new background extraction pipeline creates small, grounded notes instead of requiring the
model to infer every useful fact from isolated recalled messages.

| Layer | Scope | Example | Read path |
| --- | --- | --- | --- |
| Conversation | User + companion + current conversation | Acme interview moved to Friday; Beta interview on Thursday | Query embedding -> managed Qdrant candidates -> SQL ownership/version recheck; up to 3 notes |
| Companion profile | User + this companion, across its conversations | Hinglish; brief explanations; C# developer | Up to 5 allowed category rows directly from SQL, if enabled for this chat |

Profile categories are `preferred_name`, `language`, `communication_style`,
`professional_background`, `learning_preference`. There is one key per category. Dates,
events, temporary goals and other people's details belong to conversation scope. Model
classification is fallible: this allowlist reduces scope, but is not a semantic privacy proof.
No user-wide or cross-companion recall is implemented. A rolling full-conversation summary
is not implemented; each note represents a separate topic and can synthesize multiple cited turns.

## End-to-end flow

```mermaid
flowchart TD
  A[Authenticated user turn] --> B[Save user message + raw index job + extraction job in SQL]
  B --> C[19 recent messages + current turn]
  C --> D[Optional companion profile + conversation notes]
  D --> E[Normal JSON or SSE reply]
  B --> F[ManagedMemoryWorker claims extraction job]
  F --> G[LLM proposes create/update/no-op using bounded context]
  G --> H[Validate quotes, user sources, scope, consent and existing IDs]
  H --> I[SQL transaction: state-version gate + notes + revisions + source links + projection jobs + ack]
  I --> J[Worker claims projection job]
  J --> K[Read latest SQL projection under repeatable-read transaction]
  K --> L[Embed/upsert or delete managed Qdrant point]
  L --> M[Guarded SQL completion]
```

`OllamaMemoryExtractor` reads at most 20 source messages (default) up to the trigger turn,
with a default 16,000-character context limit; whole older messages are dropped first.
The user message is capped at 4,000 characters. Assistant messages can resolve context but
cannot be evidence. New useful facts must cite the trigger message and any earlier user
turns needed to support the statement. Exact quote, ownership and opt-in checks are server-side.
These checks do not prove that the model interpreted the quoted text correctly.

LLM output has at most 6 operations. Server accepts create/update/no-op, rejects malformed
operations and missing-information placeholders, and restricts profile keys/categories.
A matching topic updates one memory; independent topics keep separate IDs. A strictly older
source turn cannot overwrite a newer projection (timestamp plus SQL GUID order).

The extraction model runs outside the SQL transaction. Applying its result uses the
companion's `MemoryStateVersion` as an optimistic gate. An intervening user edit, deletion
or extraction makes the plan stale; the job retries against fresh state. Model-generated
text is untrusted reference data in chat input, with current user corrections taking precedence.

## SQL and Qdrant data

- `ManagedMemories`: current text, scope, topic key, version, deletion/suppression flags,
  latest source timestamp/ID; unique companion + scope + scope ID + key.
- `MemoryRevisions`: versioned text, validity, manual-edit flag and source stamp.
- `MemorySources`: revision -> source message ID + conversation ID. No transcript copy.
- `ManagedMemoryJobs`: extraction source or memory projection version, attempts,
  schedule, claim token, expiry, completion/failure fields.
- Existing `MessageIndexingJobs` and `MemoryDeletionJobs` remain for raw fallback.

Managed Qdrant collection: `companion_managed_memories_v1`, 768-dimensional Cosine by default.
Point ID = memory ID. Payload = userId, companionId, scope, scopeId, category, version,
embedding model. Text comes from SQL, not vector payload. Retrieval requires matching SQL
version, active flags, owner and current scope; an outdated point is not used.
Companion profiles are read from SQL; their vectors are stored but are not searched across chats.

The original raw collection remains. Raw indexing is retained for compatibility, which adds
background work. Raw older-message recall runs only when the current conversation has no
active structured conversation memory (or managed memory is disabled/unavailable as a service).
When structured notes exist but their vector search is down, the system uses recent history
and any enabled profile, rather than mixing possibly outdated raw messages with updated facts.
A nonempty reference block is inserted after the persona. At defaults: 1 persona + 1 optional
reference block + 19 previous + 1 current = 22 messages on the managed path. Raw fallback can
add 3 recalled messages and the optional profile block, for a default maximum of 25. Count
bounds are not a total token budget.

## User controls and deletion

`Use companion profile in this chat` applies on the next submitted message. It controls both
profile use and promotion of that submitted turn into the profile. The decision is persisted
as `AllowCompanionMemory` on the user turn; a later job cannot use opted-out evidence for
profile extraction. Conversation-specific memory still works. The extraction model also receives no companion-profile
candidates for an opted-out source, preventing cross-scope update targets. This is not a
temporary/no-storage chat mode.
Existing conversations/messages default to false in the additive migration; new chats default true.
No automatic extraction/backfill of existing history is performed.

The Memories panel lists the profile and current chat notes, opens source chats, edits text,
and forgets a saved note. User edits are independent manual assertions, so they need not cite
an old transcript. PUT/DELETE require the observed version; stale edits return 409.

Forget blanks the current text and revision text, marks a suppression tombstone, and queues
vector deletion. It blocks the same exact topic key; different model-generated keys can still
represent similar information. It does not delete source transcripts or their raw vectors.
Delete the source chat to remove raw recall too. There is no restore-suppression UI yet.

Deleting a conversation invalidates and blanks all revisions derived from it. Conversation
notes are removed. A profile is rolled back to its newest remaining valid revision, or hidden
if none exists. Source dependencies are conservatively inherited on updates; deleting one
source can invalidate a combined later revision. A separate manual correction can survive.
Deleting a companion tombstones every managed memory in both scopes and queues vector
cleanup in the same SQL save as deleting its chats. Roots/jobs intentionally survive without
companion FKs so cleanup remains durable. Tombstones and source identifiers remain: this is
not hard erasure of every metadata field or backups.

## Worker behaviour and limitations

The API hosts two workers. Each creates a DI scope; no singleton DbContext is shared.
Managed claims are conditional updates with token, expiry and observed attempt count.
Extraction defaults: 5 claims, 120-second attempt timeout, 180-second reservation, 3-second
idle poll, exponential delay starting at 10 seconds and capped at 300 seconds.
Projection/deletion jobs retry indefinitely with capped delay and have priority over extraction.
An exhausted abandoned extraction is retired after expiry. Disabled extraction still permits
queued projection cleanup. Failed jobs need operational inspection/replay; no replay UI exists.

Projection writes always read current SQL state, even for an old job. Repeatable-read holds
source locks through the Qdrant operation and guarded acknowledgement. Concurrent edits or
deletion wait, then enqueue a newer projection. This is an intentional cross-store race solution,
with transaction-duration and deadlock/timeout costs. SQL/Qdrant have eventual consistency,
idempotent effects and at-least-once attempts, not a distributed exactly-once transaction.

Counters: `companion.memory.managed.completed` and `.attempt_failures` with a bounded
`kind` label; gauge `.pending`. Raw metrics and HTTP/model telemetry remain. Do not put
private text in logs or high-cardinality user IDs in metric labels.

Remaining improvements: extraction/retrieval quality evaluation, complete token budget,
completed-job/revision retention, retry inspection/jitter/classification, fault injection,
load testing, shared-model resource contention, privacy review, deployment hardening and
dependency warning remediation. No summaries/reranker/query rewrite/model-weight training.
