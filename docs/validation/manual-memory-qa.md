# Manual end-to-end memory QA - 2026-12-09

This is a new live manual pass after the first implementation. It distinguishes real UI,
HTTP, SQL and Qdrant observations from automated coverage. Existing portfolio data is retained.

## Browser checks performed

The browser connector was unavailable, but native Chrome control worked in a fresh normal tab.
The already-signed-in portfolio account created a separate **Manual QA Memory** companion.
No existing companion/history was edited.

- Create companion through the form; open its empty Memories panel.
- Send the first streaming turn: "Call me Robin. I prefer Hinglish. My Acme interview is on
  Monday. My Beta interview is on Thursday."
- Observe streamed reply and persisted sidebar/history. Refresh Memories: Robin/Hinglish
  appear in profile; Acme/Beta are independent current-chat notes.
- Open a source-chat link: correct conversation and original messages are shown.
- Send Acme correction to Friday; the same note advances to v2. Beta stays Thursday, v1.
- Edit the language card. Empty input disables Save. Valid edit persists and displays
  "Edited by you" rather than claiming old chat evidence.
- Start a fresh chat. Actual answer recognizes Robin and Hinglish, and explicitly states
  interview companies/dates are unavailable. Its memory panel shows no conversation notes.
- Simulate a concurrent API edit while the browser editor remains open. Save shows
  "Memory changed. Refresh and try again." Cancel/Refresh recovers current text.
- Open Forget confirmation and Cancel: memory remains. Confirmed forgetting is tested
  through the real HTTP endpoint below, not claimed as a browser confirmation click.
- Uncheck profile use in a fresh chat; submit Casey/German/Delta Tuesday, explicitly local.
  Switching away/back restores the unchecked setting.

## Bug discovered and corrected

The first opted-out extraction repeatedly failed validation. The profile remained unchanged;
there was no confirmed profile leakage. Controlled local-model reproduction showed conversation
updates referencing existing companion-profile IDs, with changed category/key. The server correctly
rejected those proposals, but the entire conversation extraction could not complete.

Cause: `ReadCandidatesAsync` still supplied companion-profile candidates to an opted-out
extraction. Similar profile entries distracted the model into choosing invalid update targets.
With the same source/prompt and an empty profile candidate list, the real model instead returned
three valid conversation creates with null IDs.

Fix:

- Do not supply profile candidates when the source turn has `AllowCompanionMemory=false`.
- Clarify matching scope/category/key and create-vs-update ID rules in the extraction prompt.
- Add `OptedOutExtraction_HidesProfileCandidatesAndStillCreatesConversationTopics` regression.

After restart, the original durable job completed with the corrected implementation. Actual
Casey, German and Delta notes are conversation scoped; Robin and the manually corrected
Hinglish profile remain unchanged. The worker resumed existing durable work rather than requiring
a new source message or resetting the application database.

Full post-fix suite: **81 passed / 0 failed / 0 skipped**, including 18 SQL Server cases,
11 seconds reported test duration. Backend compiled with the same 3 inherited vulnerability
warnings. No frontend source change was needed for this fix.

## Live HTTP and isolation checks

- Anonymous application request: 401.
- Real bearer login and refresh: success.
- Empty/over-4000-character chat and whitespace memory edit: 400.
- Missing source conversation: 404.
- A newly registered separate account cannot list memories, read history, edit/forget memory,
  send normal/streaming chat into the owned conversation, or delete its companion: all 404.
- Original owner data remains intact after rejected requests.
- Stored response in the fresh chat matches the visible UI answer and contains no Acme/Beta dates.

## Live Qdrant failure and recovery

Qdrant was deliberately stopped briefly and always restored in a finally block. A versioned
manual profile edit and history read still succeeded through SQL. The new projection job recorded
an external-write failure and remained unfinished/retryable. After restart, the same job completed
on a later attempt, cleared its error and updated the actual point to the current SQL version.
This tests a real connection outage and durable projection retry, not a forced process kill or
all ambiguous-write/crash scenarios. No chat generation during the outage is claimed by this check.

## Browser/environment observation

One normal-tab Memories panel remained at Loading until page reload. Direct API and frontend
proxy returned its two rows in roughly 13/18 ms in a single diagnostic sample; reload restored
normal operation and later card interactions worked. No JavaScript error was observed in the
opened console after reload, but that does not establish a root cause for the earlier state.
A later isolated/incognito attempt rendered blank and native automation began timing out.
A complete fresh-account browser registration/login walkthrough could not be concluded.
This remains an intermittent browser/loading observation, not a proven fixed application defect.
API authentication/registration and the normal-tab flows above were verified separately.

The timings are diagnostic samples, not performance SLAs. Memory readiness depends on shared
local model resources and retries. Model interpretation and sensitive-fact classification are
not guaranteed by this manual pass.

## Final live long-history and deletion checks

- Inserted 30 neutral alternating synthetic rows into the dedicated source chat, deliberately
  without calling the model/indexer for those filler rows. The final real normal HTTP chat
  answered **Acme - Friday; Beta - Thursday**. History had 36 messages, and the correction
  was outside its final 21 entries. Every active point's version matched SQL; payload had no text.
- Actual HTTP Forget of the test preferred-name note returned 204 and removed it from memory
  views; its original Robin message remained in the transcript.
- Actual source-chat DELETE returned 204; subsequent GET returned 404. Acme/Beta projections
  became inactive. The manually authored Hinglish profile remained, and the separate opted-out
  chat retained its three conversation-only notes.
- Actual companion DELETE removed the dedicated QA companion and its remaining chats. Durable
  cleanup drained to **0 raw points, 0 managed points and 0 unfinished managed jobs** for that
  companion. Its retained SQL roots were deleted/blank tombstones.
- The pre-existing portfolio demonstration remained **40 SQL messages and 40 raw points**.

Only the dedicated test companion/chats were deleted to exercise lifecycle behaviour. Empty
synthetic isolation-test accounts and private QA evidence remain outside the committed repo.
No forced-kill/load test or complete fresh-account browser login/Stop-button walkthrough is
claimed. Backend/worker/HTTP checks and the normal-tab UI interactions above are the evidence.
