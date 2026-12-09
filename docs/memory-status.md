# Conversation memory: validation and remaining work

This tracks the current implementation, not a production-readiness certification.

## Verified

- [x] Recent window: newest 19 previous non-system messages, selected in SQL,
  plus the current turn once and the persona once.
- [x] Normal/streaming exact-order regression tests and SQL Server GUID-tie regression.
- [x] Message and indexing job saved through the same EF SaveChanges operation.
- [x] Complete assistant replies queued; interrupted partial replies saved without assistant jobs.
- [x] Worker claims jobs conditionally, generates embeddings and upserts by message ID.
- [x] Caught failures schedule retries; fifth failed attempt enters terminal state.
- [x] Live Qdrant outage/recovery: chat continues and the same job completes after restart.
- [x] Real search-service smoke checks: user/conversation/model filtering and ID exclusions.
- [x] Recall merge/fallback tests for normal and streaming paths, including foreign and recent candidates.
- [x] Automated history/worker/configuration suite: 48 passed, 0 failed, 0 skipped.
- [x] Indexing completed/failed-attempt counters, duration histogram and SQL pending
  gauge. Pending includes reservations/retries, excludes terminal jobs and records
  zero when drained; actual metric-listener regression coverage is included.
- [x] Indexing claims enforce the configured attempt cap atomically; exhausted
  abandoned jobs retire after lock expiry. Ten SQL Server tests cover final-attempt
  shutdown/restart, expiry recovery, concurrent candidates and stale-owner writes.
  See [worker reliability evidence](validation/worker-reliability.md).
- [x] Worker drains due jobs without the idle polling delay between jobs; a two-job
  regression checks completion before the configured 60-second idle interval.
- [x] Direct IConfiguration access, startup value validation and non-default
  recall/retry settings tested. Local API startup/health checked without seeding data.
- [x] Live long-history recall: normal and streaming routes, actual outgoing model-input
  inspection, and no-recall negative controls. See [demo evidence](validation/long-history-recall.md).
- [x] Retained portfolio account: 20 real HTTP chat turns (40 messages), normal and
  streaming old-memory recall, browser login/history, account isolation and token
  refresh; all 40 jobs completed and 40 Qdrant points verified. See
  [retained demo evidence and IDs](validation/portfolio-demo.md).
- [x] Conversation/companion deletion queues independent cleanup records in the
  same SQL save as deletion. Worker deletes owner/conversation-filtered Qdrant
  points, retries failures across restarts and guards completion by ownership.
- [x] Real SQL Server delete-versus-index tests for conversation and companion
  deletion; atomic rollback and cleanup ownership tests; live Qdrant scope and
  old-model cleanup checks. Retained demo remains 40 messages/40 points.
  See [deletion evidence and design](validation/memory-deletion.md).

The current scope searches within the authenticated user's current conversation.
Cross-conversation memory is not implemented.

## Remaining, in priority order

1. **Worker hardening still needed:** processing-timeout, forced process-kill and
   infrastructure fault-injection tests. Attempt caps, a real SQL concurrent-claim
   race and expired/replaced-owner completion/failure rejection are now covered.
   Due jobs now drain sequentially without an inter-job sleep. Idle, lost-claim and
   cycle-error paths retain the polling delay. Load testing/batching remain unvalidated.
   Extend failure injection to crashes/ambiguous Qdrant write responses during deletion,
   SQL deadlock/timeout recovery, and cleanup starvation under sustained deletion load.
2. **Context bounds:** enforce a token/size budget, including long assistant replies.
   Three recalled messages is a count limit, not a token limit.
3. **Retry operations:** distinguish permanent/transient failures, add jitter where useful,
   provide safe inspection/replay of failed jobs, and decide completed-job retention.
   Cleanup retries indefinitely with a capped delay, so alert on repeatedly failing jobs.
4. **Model-change rebuild only:** historical pre-feature backfill is not required by the
   owner. On 2026-12-09 the owner authorized a full application-data reset: accounts,
   companions, conversations, messages, jobs and Qdrant points were cleared and zero
   counts verified. SQL schema/seven migrations and both Qdrant collection configurations
   were retained. A future embedding-model change still requires a compatible new
   collection/rebuild strategy.
5. **Collection/index checks:** direct configuration access and startup value validation are
   implemented. Remote collection-compatibility checks and Qdrant keyword payload
   indexes for filters remain pending.
6. **Observability:** indexing and deletion backlog age/count, attempt/failure metrics, indexing/retrieval/chat
   latency, and alerts without logging private message content.
7. **Further retrieval tests:** same-owner other-conversation rejection, deleted/stale IDs,
   newer and tied-boundary candidates, request cancellation and search timeout, short
   history fast path, and atomic message/job rollback.
8. **Cleanup/documentation:** unused inline-indexing constructor dependency and its
   obsolete test fake were removed; the current 48-case suite passes. Continue documentation
   cleanup and review dependency vulnerability warnings.

Performance/load testing, cross-conversation recall, query rewriting and reranking
are not validated by the existing tests or live smoke demos.

## Deferred memory enhancements

The owner deferred changes to what is stored/retrieved: message-batch summaries,
selective fact extraction and comparisons with raw-message recall. Relevance tuning,
hybrid search and cross-conversation recall can be evaluated separately. The current
implementation continues indexing original messages and recalling within a conversation.

## Next configuration and telemetry work

Implemented non-secret JSON settings, direct IConfiguration access and startup value validation.
Environment-specific deployment values override defaults; credentials belong in local
user secrets or the deployment's secret manager/environment injection. Settings are
read in service constructors and changes require an application restart. Typed-options
classes were removed in favor of the owner's preferred direct configuration approach.

Centralized settings:

- Qdrant collection and embedding dimension; use the configured embedding model
  consistently in generation, indexing metadata and search filters.
- Retrieval result count, maximum allowed count and timeout. Keep the recent-window
  contract explicit and tested if made configurable.
- Worker poll interval, reservation duration, processing timeout, maximum attempts,
  initial retry delay and maximum retry delay. Validate timeout/reservation relationships.

Existing OpenTelemetry captures ASP.NET/HTTP/model activity. Memory-specific measures
still needed: terminal-failure/retry breakdowns, deletion metrics, retrieval duration/
outcome/result count, and oldest-job age. Indexing count/duration/pending are now
implemented. Avoid user/message IDs and
message text as metric labels. Obsolete ChatServices indexing dependencies were
removed with matching test updates. Memory-specific metrics remain pending.
