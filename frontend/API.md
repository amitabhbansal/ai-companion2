# AI Companion API

Base URL in local development: `http://localhost:5290`. Controller JSON uses camelCase. All `/api/*` application endpoints require `Authorization: Bearer <accessToken>`. The app maps ASP.NET Core Identity endpoints at the root.

Request bodies are validated. Violations return `400` Problem Details with an `errors` object. Limits: chat `message` 1-4000 characters; companion `name` and `relationshipType` 1-60; companion `personality` and `communicationStyle` 1-2000.

## Authentication

### POST `/register`
Authentication: No. Body: `{ "email": "person@example.com", "password": "Passw0rd!" }`. Response: `200 OK` with no response body. Creates an Identity user; validation/Identity failures return `400` Problem Details. Example: `curl -X POST http://localhost:5290/register -H 'Content-Type: application/json' -d '{"email":"person@example.com","password":"Passw0rd!"}'`.

### POST `/login`
Authentication: No. Body: `{ "email": "person@example.com", "password": "Passw0rd!", "twoFactorCode": null, "twoFactorRecoveryCode": null }`. Optional query parameters are `useCookies` and `useSessionCookies`; omit both for bearer tokens. Response: `200 { "tokenType":"Bearer", "accessToken":"...", "expiresIn":3600, "refreshToken":"..." }`. Example: `curl -X POST http://localhost:5290/login -H 'Content-Type: application/json' -d '{"email":"person@example.com","password":"Passw0rd!"}'`.

### POST `/refresh`
Authentication: No. Body: `{ "refreshToken": "..." }`. Response: the same access-token response as login. Exchanges a valid refresh token. Example: `curl -X POST http://localhost:5290/refresh -H 'Content-Type: application/json' -d '{"refreshToken":"..."}'`.

### GET `/confirmEmail`
Authentication: No. Query: `userId`, `code`, and optional `changedEmail`. Response: `200 OK` with no body. Confirms an email or email change. Example: `curl 'http://localhost:5290/confirmEmail?userId=USER_ID&code=CODE'`.

### POST `/resendConfirmationEmail`
Authentication: No. Body: `{ "email": "person@example.com" }`. Response: `200 OK` with no body. Resends confirmation when email services are configured. Example: `curl -X POST http://localhost:5290/resendConfirmationEmail -H 'Content-Type: application/json' -d '{"email":"person@example.com"}'`.

### POST `/forgotPassword`
Authentication: No. Body: `{ "email": "person@example.com" }`. Response: `200 OK` with no body; validation can return `400` Problem Details. Begins password-reset flow. Example: `curl -X POST http://localhost:5290/forgotPassword -H 'Content-Type: application/json' -d '{"email":"person@example.com"}'`.

### POST `/resetPassword`
Authentication: No. Body: `{ "email":"person@example.com", "resetCode":"CODE", "newPassword":"Passw0rd!" }`. Response: `200 OK` with no body; validation can return `400` Problem Details. Example: `curl -X POST http://localhost:5290/resetPassword -H 'Content-Type: application/json' -d '{"email":"person@example.com","resetCode":"CODE","newPassword":"Passw0rd!"}'`.

### GET and POST `/manage/info`
Authentication: Yes. `GET` has no body and returns `200 { "email":"person@example.com", "isEmailConfirmed":false }`. `POST` body: `{ "newEmail": "new@example.com", "newPassword": "Passw0rd!", "oldPassword": "OldPassw0rd!" }`; returns that same profile response. Updates identity email/password. Example: `curl http://localhost:5290/manage/info -H 'Authorization: Bearer TOKEN'`.

### POST `/manage/2fa`
Authentication: Yes. Body fields are `enable`, `twoFactorCode`, `resetSharedKey`, `resetRecoveryCodes`, and `forgetMachine`. Response: `200 { "sharedKey":"...", "recoveryCodesLeft":0, "recoveryCodes":["..."], "isTwoFactorEnabled":true, "isMachineRemembered":false }`. Manages two-factor setup and recovery. Example: `curl -X POST http://localhost:5290/manage/2fa -H 'Authorization: Bearer TOKEN' -H 'Content-Type: application/json' -d '{"enable":true}'`.

## Application

### GET `/api/companions`
Authentication: Yes. Body: none. Response: `200 [{ "id":"GUID", "name":"Avery", "relationshipType":"Friend", "personality":"Warm", "communicationStyle":"Conversational", "createdAt":"2026-09-14T00:00:00Z" }]`. Returns only companions owned by the authenticated user. Example: `curl http://localhost:5290/api/companions -H 'Authorization: Bearer TOKEN'`.

### POST `/api/companions`
Authentication: Yes. Body: `{ "name":"Avery", "relationshipType":"Friend", "personality":"Warm and curious", "communicationStyle":"Clear and conversational" }`. Response: one companion object in the preceding shape. Creates a companion for the authenticated user. Example: `curl -X POST http://localhost:5290/api/companions -H 'Authorization: Bearer TOKEN' -H 'Content-Type: application/json' -d '{"name":"Avery","relationshipType":"Friend","personality":"Warm","communicationStyle":"Conversational"}'`.

### PUT `/api/companions/{id}`
Authentication: Yes. Body: same shape as `POST /api/companions`; all four fields are replaced. Response: the updated companion object. Returns `404` when the companion is not owned by the user. Existing conversations keep working and pick up the new personality on the next turn. Example: `curl -X PUT http://localhost:5290/api/companions/COMPANION_ID -H 'Authorization: Bearer TOKEN' -H 'Content-Type: application/json' -d '{"name":"Avery","relationshipType":"Mentor","personality":"Direct","communicationStyle":"Terse"}'`.

### DELETE `/api/companions/{id}`
Authentication: Yes. Body: none. Response: `204`. Deletes the companion along with all of its conversations and their messages. Returns `404` when the companion is not owned by the user. Example: `curl -X DELETE http://localhost:5290/api/companions/COMPANION_ID -H 'Authorization: Bearer TOKEN'`.

### GET `/api/chat/conversations`
Authentication: Yes. Body: none. Response: `200 [{ "id":"GUID", "companionId":"GUID", "companionName":"Avery", "lastMessage":"Hello", "lastMessageAt":"2026-09-14T00:00:00Z", "createdAt":"2026-09-14T00:00:00Z" }]`. Lists only the user's conversations, ordered by last activity. Example: `curl http://localhost:5290/api/chat/conversations -H 'Authorization: Bearer TOKEN'`.

### GET `/api/chat/conversations/{id}`
Authentication: Yes. Body: none. Response: `200 { "id":"GUID", "companionId":"GUID", "companionName":"Avery", "messages":[{ "id":"GUID", "role":"user", "content":"Hello", "createdAt":"2026-09-14T00:00:00Z" }] }`. The backend returns string roles: `system`, `user`, and `assistant`; the client adapter maps them to numeric UI roles. Returns `404` when that conversation is not owned by the user. Example: `curl http://localhost:5290/api/chat/conversations/CONVERSATION_ID -H 'Authorization: Bearer TOKEN'`.

### DELETE `/api/chat/conversations/{id}`
Authentication: Yes. Body: none. Response: `204`. Deletes the conversation and its messages; the companion is untouched. Returns `404` when the conversation is not owned by the user. Example: `curl -X DELETE http://localhost:5290/api/chat/conversations/CONVERSATION_ID -H 'Authorization: Bearer TOKEN'`.

### POST `/api/chat`
Authentication: Yes. For a new conversation body is `{ "companionId":"GUID", "message":"Hello" }`; for an existing conversation body is `{ "conversationId":"GUID", "message":"Hello again" }`. Response: `200 { "conversationId":"GUID", "message":"The generated assistant response" }`. A new request requires `companionId`; an existing request derives its companion from `conversationId`, so `companionId` is unnecessary. The backend persists both messages before replying. Example: `curl -X POST http://localhost:5290/api/chat -H 'Authorization: Bearer TOKEN' -H 'Content-Type: application/json' -d '{"companionId":"COMPANION_ID","message":"Hello"}'`.

### POST `/api/chat/stream`
Authentication: Yes. Body: identical to `/api/chat`. Response: `200 text/event-stream`. Emits a single `start` event (`data: { "conversationId":"GUID" }`) before generation, then one `delta` event per chunk (`data: { "text":"partial" }`), then `done` (`data: { "conversationId":"GUID" }`) once the reply has been persisted. Setup failures return a JSON `400`/`404` before the stream starts; a failure mid-stream arrives as an `error` event (`data: { "message":"..." }`). Hanging up mid-stream (the client's stop button) persists whatever was generated so far, so the absence of `done` means the reply was cut short, not lost. This is what the web client uses. Example: `curl -N -X POST http://localhost:5290/api/chat/stream -H 'Authorization: Bearer TOKEN' -H 'Content-Type: application/json' -d '{"companionId":"COMPANION_ID","message":"Hello"}'`.

### GET `/health`
Authentication: No. Body: none. Response: `200 { "status":"Healthy" }`. Health check. Example: `curl http://localhost:5290/health`.
## Extracted memory controls

Normal and streaming chat bodies accept optional `useCompanionMemory` (boolean).
It is saved on the conversation and applies to this submitted turn. New chats default true;
existing migrated chats default false. False disables profile reading/promotion for that turn,
while conversation notes and transcript persistence continue. The history response includes
`useCompanionMemory`. The history-view message list is otherwise unchanged.

All following routes require bearer authentication and companion ownership:

- `GET /api/companions/{companionId}/memories?conversationId={id}`: profile plus the
  requested owned chat's notes. Omit conversationId for profile only. Returns an array of
  `{id, scope, category, text, version, updatedAt, sources:[{conversationId,messageId}]}`.
- `PUT /api/companions/{companionId}/memories/{memoryId}`: `{text,version}`, text 1-500
  characters, version >=1. Returns the updated memory. A manual correction is independent
  of old chat sources. Stale version returns 409; missing/foreign record returns 404.
- `DELETE /api/companions/{companionId}/memories/{memoryId}?version={observedVersion}`:
  204 after SQL suppression and durable vector-deletion enqueue; physical index cleanup
  is asynchronous. Same 409/404 semantics. Source chats are retained.

Forgetting blocks the exact saved topic key, not all possible semantic paraphrases. Source
chat deletion invalidates derived revisions and can remove/roll back profile contributions.
