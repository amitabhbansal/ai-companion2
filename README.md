# AI Companion 2

Learning rebuild of the AI Companion backend, using ASP.NET Core, Identity, SQL Server, Microsoft.Extensions.AI, and Ollama.
The `frontend/` folder reuses the original React client, adapted to this API.

## Local development

1. Start Docker Desktop and the `companion-sql` container. Wait for SQL Server readiness.
2. Start Ollama and ensure the model named in your local configuration is installed.
3. Configure `ConnectionStrings:DefaultConnection` and `Ollama` using your local settings or user secrets. Use `appsettings.Example.json` as the reference.
4. Apply existing migrations with `dotnet ef database update` when needed.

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

```bash
dotnet build
```

Inside `frontend/`, run `npm run build` and `npm run lint`.

Dependency audit warnings remain in the inherited frontend and backend packages; dependency remediation is separate from the client integration.

## Monitoring

See [Monitoring/README.md](Monitoring/README.md) for the local Aspire dashboard, OpenTelemetry configuration, and how to inspect requests/model calls.
