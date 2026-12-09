# Local monitoring

OpenTelemetry collects telemetry; OTLP transports it to the standalone Aspire dashboard.
No Aspire AppHost or change to your application architecture is required.

## What to inspect

- **Traces:** one incoming HTTP request, its model call, and the outbound Ollama HTTP call. Chat requests carry `conversation.id` and `companion.id` trace tags.
- **Metrics:** HTTP request duration, AI operation duration, token usage when the provider reports it, and available streaming timing measurements.
- **Memory metrics:** indexing completions, recorded failed attempts, attempt duration,
  and `companion.memory.indexing.pending`. Pending is a SQL snapshot of unfinished,
  non-terminal jobs, including scheduled retries and active reservations. It refreshes
  at the start of each worker cycle, including idle cycles; a long-running attempt
  delays the next refresh. SQL count failures do not publish a misleading zero.
  Every worker observes the shared queue: do not sum pending counts across replicas.
- **Structured logs:** existing ILogger messages, including streaming errors, with trace IDs connecting them to requests.

Metrics use model/operation dimensions, not user or conversation IDs. Prompt and reply capture is explicitly disabled in the AI telemetry client. Do not put tokens, passwords, or chat content into new log messages.
SQL queries may appear in logs, but EF sensitive-data logging is not enabled.

## Start

Docker Desktop must be running. From the repository root:

```bash
docker compose -f compose.monitoring.yaml up -d
docker logs companion2-dashboard
```

Open the login URL printed in the logs, normally `http://localhost:18888/login?t=...`.
Keep the token private. The dashboard web page uses browser-token authentication.
All published monitoring ports are bound to localhost.

The generated `.env.monitoring` file contains the dashboard telemetry-read API key and is ignored by Git.
On a new checkout, copy `monitoring.env.example` to `.env.monitoring` and replace the placeholder with a random secret (for example, generate one with `openssl rand -hex 32`). This key is for programmatic dashboard reads, not app login or OTLP ingestion.

Restart the backend after the dashboard starts:

```bash
dotnet run --launch-profile http
```

Start the frontend normally and send a chat message. Select `ai-companion2` in the dashboard's Structured logs, Traces, or Metrics view. Standalone mode does not manage your processes or show an AppHost resource lifecycle.

Traces/logs are batched and can take a few seconds to appear. Metrics normally export every 60 seconds. For a shorter local interval:

```bash
OTEL_METRIC_EXPORT_INTERVAL=5000 dotnet run --launch-profile http
```

The default OTLP destination is `http://localhost:4317` (gRPC). If you run the API inside Docker later, localhost will refer to its own container, so configure the collector address accordingly.

## Configuration

`appsettings.Example.json` documents the optional Telemetry section:

- `Enabled`: enable or disable this monitoring registration; default true.
- `ServiceName`: dashboard resource name; default `ai-companion2`.
- `OtlpExporter`: export to a collector/dashboard; default true.
- `ConsoleExporter`: print detailed telemetry for diagnosis; default false.

The standard `OTEL_EXPORTER_OTLP_ENDPOINT` and `OTEL_EXPORTER_OTLP_PROTOCOL` environment variables override the exporter destination/protocol.
To work without a dashboard, pass `--Telemetry:Enabled false` to the API.

## Limitations

This is local development monitoring, not production alerting or durable telemetry storage. The standalone container has no persistent data volume; do not rely on its history surviving recreation.
The OTLP receiver accepts telemetry from trusted local applications without an API key; keep its ports on localhost. Browser/API authentication does not authenticate ingestion.
SQL query tracing, frontend/browser telemetry, uptime alerting, and a production collector are not included.

## Stop

```bash
docker compose -f compose.monitoring.yaml stop
```

Source references: [OpenTelemetry .NET exporters](https://opentelemetry.io/docs/languages/dotnet/exporters/), [Aspire standalone dashboard](https://aspire.dev/dashboard/standalone/).

## Two-layer memory worker

The `AICompanion2.Memory` meter also exports:

- `companion.memory.managed.completed`: committed job completions, with `kind=extract|index`.
- `companion.memory.managed.attempt_failures`: guarded failure transitions, same bounded label.
- `companion.memory.managed.pending`: unfinished nonterminal jobs (including locked/future retry jobs).

The profile is read from SQL and conversation notes are searched in the separate managed
collection. These counters do not measure extraction factual accuracy. Backlog age, model
quality metrics, alerts and a dedicated extraction-duration histogram remain future work.
