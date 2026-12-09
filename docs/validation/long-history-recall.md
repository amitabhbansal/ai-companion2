# Live long-history recall demo — PASS

Validation date: 2026-12-09 (Asia/Kolkata).

Used the real application, SQL Server 2022, Qdrant, Ollama `embeddinggemma`
and the configured `qwen3-vl:8b-instruct` chat model. No application source or
saved configuration was changed for the demo. A temporary localhost forwarding
proxy observed the synthetic model requests; all inference stayed on local Ollama.

## Setup and evidence

1. Created a fresh synthetic account and companion through the real API.
2. Created separate normal/streaming conversations with different random project
   codenames, preventing the normal test's answer from helping the streaming test.
3. Sent each original fact through the real chat API. Seeded 22 unrelated filler
   messages and their indexing jobs directly into SQL in one transaction per
   conversation. Together with the original user/assistant exchange, this gave
   24 stored messages before each recall query. These were synthetic fixtures,
   not 24 independent LLM turns.
4. Waited for all 48 initial indexing jobs to complete. Retrieved each fact point
   from Qdrant and checked its 768-dimensional vector.
5. Verified the fact's codename was absent from the recent 19 messages.
6. Asked: "What exact project codename did I tell you earlier? Reply with only the
   codename. If it is absent from the supplied conversation, reply UNKNOWN."
7. Inspected the actual request forwarded to the chat model: exactly one persona,
   three recalled snippets including the original fact, the correct recent 19 in
   order, and the current query exactly once. Total: 24 model messages.
8. Issued a direct local no-recall control with the same persona/recent/query input,
   removing only the recalled snippets. Both controls returned `UNKNOWN`.
9. Confirmed each API conversation retained 26 messages after its query/answer.
   Final SQL state for both conversations: **52 jobs, 52 completed, 0 failed**.

| Path | Random fact and actual answer | No-recall control | API duration |
|---|---|---|---|
| Normal | `saffron-f0bc6f7bdb` | `UNKNOWN` | 4.83 s |
| Streaming, fully consumed | `saffron-25a5589b9e` | `UNKNOWN` | 3.37 s |

Durations are single warm local observations, not latency benchmarks or SLAs.

## Inspection IDs

- Companion: `25e9b1a7-69a6-4a00-b120-ddfe33380110`
- Normal conversation: `d1926c0e-8842-4836-8542-6af2687fc074`
- Normal original fact message: `875e8f21-d3f0-4f67-aaef-518080a1760c`
- Streaming conversation: `6c5825fc-dc1d-4eac-8b58-be628c9aa368`
- Streaming original fact message: `8cc6f506-6209-490c-b04f-d197f6366fed`

Synthetic demo records/vectors were initially retained for inspection. They were
subsequently deleted in the owner's authorized full application-data reset on
2026-12-09; the IDs above are historical evidence, not currently inspectable records.
No passwords or access tokens are stored here. Existing user conversations were
not edited during the demo; the later reset intentionally cleared all application data.

The first fixture-seeding attempt failed because sqlcmd's connection needed
`QUOTED_IDENTIFIER ON` for the filtered job index. The script was corrected using
sqlcmd `-I` and `SET XACT_ABORT ON`; the successful evidence above is from a fresh run.

The latest automated suite also passed **12/12**, including real SQL Server GUID
ordering and fake-client recall/privacy/fallback checks. This live demo establishes
the specified recall behavior; it does not certify production readiness, load
capacity or multi-worker crash safety. Remaining work is tracked in
[memory-status.md](../memory-status.md).
