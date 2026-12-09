# AI Companion 2

Learning rebuild of the AI Companion backend, using ASP.NET Core, Identity, SQL Server, Microsoft.Extensions.AI, and Ollama.
The `frontend/` folder reuses the original React client, adapted to this API.

## Local development

1. Start Docker Desktop and the existing `companion-sql` container. Start Qdrant with Compose (see below). Wait for SQL Server readiness.
2. Start Ollama and ensure the model named in your local configuration is installed.
3. Configure `ConnectionStrings:DefaultConnection` and `Ollama` using your local settings or user secrets. Use `appsettings.Example.json` as the reference.
4. Apply existing migrations with `dotnet ef database update` when needed.

### Infrastructure: SQL Server and Qdrant

`compose.yaml` manages only Qdrant, using a persistent Docker volume and localhost
ports. No `.env` file or SQL password is required to start it:

```bash
docker compose up -d qdrant
docker compose ps
curl -fsS http://localhost:6333/collections
```

SQL Server continues to run in the existing, separately managed `companion-sql`
container on port 1433. Its connection string stays in local application settings
or user secrets. This Compose file does not create or manage a SQL Server instance.
The existing SQL container has no mounted data volume; keep it intact to retain
its data. Ollama also runs separately on the host.

Endpoints:

- Existing SQL Server: `localhost,1433`.
- Qdrant REST: `http://localhost:6333`.
- Qdrant dashboard: `http://localhost:6333/dashboard`.
- Qdrant gRPC for the .NET client: `localhost:6334`.

`docker compose down` stops/removes the Qdrant container while retaining its
named volume. Adding `-v` deletes that volume and its data. Neither command manages
the existing SQL container.
The API does not yet store vectors in Qdrant; this file only prepares infrastructure.

Backend terminal, in this directory:

```bash
dotnet run --launch-profile http
```

Frontend terminal:

```bash
cd frontend
npm ci
npm run dev
```

Open http://127.0.0.1:5174. The default development proxy uses the API at http://localhost:5290.
Restart the backend after code changes; a running older build may return outdated response fields.

To use another API port temporarily:

```bash
API_PROXY_TARGET=http://localhost:5293 npm run dev
```

See [frontend/README.md](frontend/README.md) for client checks and [frontend/API.md](frontend/API.md) for the API contract.
The frontend normalizes backend string roles to its existing numeric UI representation.

## Verification

### Memory configuration

Memory settings live in the `Memory` section of `appsettings.json`; the committed
`appsettings.Example.json` is a template and is not loaded automatically. Local
`appsettings.json` is gitignored. Services receive `IConfiguration` and read their
required values directly in their constructors with `GetValue<T>` or the string
indexer. Constructor fallback defaults preserve the existing behavior. Restart
the app to apply changes.

- `CollectionName`, `Dimensions`: shared by indexing and retrieval.
- `Retrieval`: `MaxResults`, `MaxAllowedResults`, `TimeoutSeconds`.
- `Indexing`: `MaxAttempts`, `PollIntervalSeconds`, `ProcessingTimeoutSeconds`,
  `LockDurationSeconds`, `InitialRetryDelaySeconds`, `MaxRetryDelaySeconds`.
  Each successful claim consumes an attempt, including attempts interrupted by shutdown.
  Once the last claim expires, an unfinished job becomes failed with `RetryLimitExceeded`
  rather than being indexed again. Active reservations are left alone.
- Existing `Ollama` settings provide endpoint, chat model,
  embedding model and optional `Think`. Generation, point metadata and model filters
  now use the same configured embedding-model name.

For deployments, environment variables override JSON defaults, for example
`Memory__Indexing__MaxAttempts=8` or `Memory__Retrieval__MaxResults=2`.
Command-line overrides also work, for example:

```bash
dotnet run --launch-profile http -- --Memory:Retrieval:MaxResults=2
```

`Configuration/ConfigurationValidation.cs` is called once from `Program.cs` before
services start. Invalid ranges and `ProcessingTimeoutSeconds >= LockDurationSeconds`
fail startup. There are no typed-options classes or options binding registrations.
Changing the model/dimension/collection is a coordinated migration: an existing
Qdrant collection is not resized or rebuilt by configuration binding. Runtime
vector-length checks remain in place. The recent 19-message window stays fixed as
the tested history contract; a recall count is still not a token budget.

Keep passwords/API keys out of committed JSON. Use user secrets locally and the
deployment's secret manager or injected environment variables in production.
Metrics additions are tracked separately in [memory-status.md](docs/memory-status.md).

### Conversation memory deletion

Apply migrations with `dotnet ef database update` before starting the updated API.
Conversation/companion deletion atomically enqueues `MemoryDeletionJobs` in SQL.
The existing worker deletes the matching owner/conversation points from Qdrant;
cleanup can finish after the HTTP delete response. Cleanup shares the worker's
polling, lock, processing-timeout and retry-delay settings. `MaxAttempts` applies
only to indexing: deletion retries indefinitely with capped delay until successful.

Indexing holds SQL source-row read locks through its external write, so deletion
waits for active indexing before cleanup is queued. This can delay a delete request
and holds a database transaction during indexing. See
[design, live checks and limitations](docs/validation/memory-deletion.md).

```bash
dotnet build
```

Inside `frontend/`, run `npm run build` and `npm run lint`.

Dependency audit warnings remain in the inherited frontend and backend packages; dependency remediation is separate from the client integration.

## Monitoring

See [Monitoring/README.md](Monitoring/README.md) for the local Aspire dashboard, OpenTelemetry configuration, and how to inspect requests/model calls.
