# Two-layer memory validation - 2026-12-09

## Automated

`dotnet test tests/ai-companion2.Tests --no-restore --disable-build-servers`
with `COMPANION_TEST_SQLSERVER_CONNECTION_STRING` supplied privately from local configuration:
**80 passed / 0 failed / 0 skipped**, 9 seconds reported test duration. The SQL tests create
and drop isolated temporary databases, never the configured application database.

Thirty-two new cases extend the earlier 48: extracted multi-topic revisions and evidence,
out-of-order source protection, malformed/unsupported operations, missing-information rejection,
no-op, profile isolation, opt-out, stale vector versions, search outage, edit/version/Forget,
source invalidation/manual edits, rollback, stale projection/claim and normal/streaming context.
Five new SQL Server cases cover extraction context GUID order, a concurrent user edit invalidating
an LLM plan, projection-versus-delete serialization, capped extraction failure and uncapped
projection retry. Together with 13 earlier SQL cases, 18 use the real provider.

The first broad run found a SQLite test-fixture race: concurrent contexts shared the same physical
connection while the provider registered functions. Deletion tests now use separate connections
into a named shared-memory database; an anchor keeps it alive. This was a fixture fix, not a
production SQL change. Earlier feature tests also caught missing explicit EF revision insertion;
the implementation now explicitly adds newly generated GUID revision rows.

Backend build: 0 errors, 3 inherited vulnerability warnings (Microsoft.OpenApi / Pkcs).
Frontend `npm run build` and `npm run lint`: pass.
Additive migration `20261209151327_AddTwoLayerManagedMemory` applied successfully; no reset.

## Live dependencies and synthetic scenario

Real local SQL Server, Qdrant and Ollama (`qwen3-vl:8b-instruct`, `embeddinggemma`, 768/Cosine).
An isolated test account/companion was created. Credentials remain private outside this repo/PDF.

1. User states C# developer, Hinglish, short explanations with examples, Acme interview Monday.
   Background extraction created profile categories and an Acme conversation note; vector jobs completed.
2. The model also produced an unsupported absence fact, "name not specified". It was removed
   using Forget. The extraction prompt now explicitly forbids filling missing categories and the
   validator rejects missing-information placeholders; a regression covers this. This demonstrates
   that a source quote alone is not factual-interpretation validation. The revised prompt was used
   in subsequent live turns; a broad quality evaluation remains future work.
3. User corrects Acme to Friday and introduces Beta interview Thursday. Acme updates its existing
   note/version, Beta is independent. Both were visible through the authenticated memory API.
4. User edits professional background via PUT; version increments. Repeating the stale version
   returns HTTP 409.
5. A new conversation on the streaming route consumes SSE through `done`. Actual answer:
   "Hinglish, short + examples. No, I don't know your interview dates - you didn't share them."
   (Punctuation normalized here.) The new chat memory view contained only the companion profile;
   no Acme/Beta event note crossed conversations. Preference wording still partly reflected language/
   recent model phrasing; deterministic scope assertions are in the automated tests.
6. Forget removes communication-style memory from the active API result; the original transcript remains.
7. Thirty neutral alternating user/assistant messages were inserted directly into the original test
   chat, without creating model calls/jobs for those filler rows. This deliberately moves the earlier
   facts outside recent history. The following real normal HTTP chat answered:
   "Beta: Thursday. Acme: Friday." Source correction was outside the final 21 transcript entries.
8. For each active memory, the real Qdrant point version matched SQL, and vector payload contained
   no text. No replay of a historical assistant-only claim was used as extraction evidence.

Live CRUD here covered edit/Forget, not a new full browser visual test. Source/companion deletion
and concurrent indexing serialization are covered by real SQL tests plus earlier raw live deletion
checks. They should not be described as newly repeated full infrastructure outage/forced-kill tests.

The existing portfolio demonstration conversation remains 40 SQL messages / 40 raw Qdrant points.
The new isolated live conversation was retained as additional synthetic demo data.

## Runtime caveats

Background extraction adds a separate LLM workload and can contend with chat for the same local
model resources. It is asynchronous but not free or guaranteed ready for the immediately next turn.
No production latency/throughput claim follows from this smoke test. Browser automation could not
obtain a usable page during this run; frontend build/lint and live HTTP APIs are the verified paths.
