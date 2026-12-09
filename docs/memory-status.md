# Memory: implementation, evidence and remaining work

Current architecture: [two-layer memory](two-layer-memory.md). This is a portfolio milestone,
not a production-readiness certification. Older validation reports describe their dated snapshot.

## Implemented and checked

- SQL-bounded recent 19 previous messages + current once; persona once; normal/streaming
  parity and actual SQL Server GUID-tie ordering. Full history-view behaviour retained.
- Existing raw indexing/deletion outboxes, guarded leases, retries, pending metrics and
  recent-window fallback remain; raw recall is bypassed when active conversation notes exist.
- Background LLM extraction: independent topic notes, exact user-quote provenance, create/
  update/no-op, limited stable profile categories, consent persisted per source turn.
- Conversation facts remain current-conversation scoped. The narrow profile can cross chats
  only for the same user and companion; per-chat profile opt-out controls reading/promotion.
- SQL current projections, revision history, source links and durable vector projection jobs.
  Optimistic companion state gate prevents stale extraction overwriting edits/deletion.
- Latest-state vector writes, SQL-version validation on recall, source deletion invalidation,
  profile rollback/hiding, durable tombstones and companion-wide cleanup.
- Memory API and frontend controls: view, refresh, source chat, edit, version conflict and Forget.
- Direct JSON/IConfiguration settings, startup validation, managed completion/failure/pending metrics.
- Final regression suite: **81 passed, 0 failed, 0 skipped**, including 18 real SQL Server cases.
  Frontend production build/lint passed. See [new validation](validation/two-layer-memory.md).
- Live Ollama/Qdrant/SQL: extracted profile and event notes, independent topics, corrected date,
  fresh-chat profile without event leakage, 30-message filler/long recall, edit/conflict/Forget.
- Existing retained portfolio demo preserved: 40 messages and 40 original raw vector points.

## Remaining, in sensible priority order

1. Evaluate extraction and retrieval quality on a larger synthetic set. Source quotes and
   category checks do not prove correct interpretation; especially test false profile promotion,
   topic deduplication, negation, multilingual corrections and old/new preference merging.
2. Enforce a total token/size budget across persona, reference block, recent messages and
   raw fallback. Extraction has separate count/character limits; model input does not yet.
3. Operational polish: safe failed-job inspection/replay, completed-job/revision retention,
   permanent/transient error classification, jitter and oldest-backlog-age alerts. Projection
   cleanup retries indefinitely; watch repeated failures. No restore-suppression UI exists.
4. Performance and deployment: load/fault injection, transaction duration/deadlocks, crash
   recovery under ambiguous external writes, model/GPU contention, worker isolation if needed,
   SQL backup/persistent volume, secrets/TLS/rate limits and dependency vulnerability remediation.
5. Improve privacy controls if required: sensitive-fact policy, explicit profile approval,
   semantic suppression instead of exact-key suppression, complete erasure/retention policy.
   Current Forget retains transcripts; source deletion retains scrubbed tombstone metadata.

## Deliberately deferred

Rolling summaries, user-wide/cross-companion recall, reranking, query rewriting, hybrid search,
model-weight training and automatic historical backfill. None is required for the current demo.
An embedding-model change still needs a compatible new collection and rebuild strategy.

A subsequent [manual QA pass](validation/manual-memory-qa.md) verified the normal-tab UI,
real dependency outage/recovery and deletion cleanup. It found and fixed opted-out extraction
receiving profile candidates; the full post-fix suite has 81 passing cases. Browser loading was
intermittent and later native automation timed out, so fresh-account UI login, Stop-button
walkthrough and a complete accessibility audit remain unverified. Earlier PDF/evidence files
retain their original snapshot counts.

Historical evidence: [long raw recall](validation/long-history-recall.md),
[portfolio demo](validation/portfolio-demo.md), [raw deletion](validation/memory-deletion.md),
[raw-worker reliability](validation/worker-reliability.md).
