using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

public static class MonitoringExtensions
{
    public const string AiSourceName = "AICompanion2.AI";

    public static WebApplicationBuilder AddCompanionMonitoring(this WebApplicationBuilder builder)
    {
        if (!builder.Configuration.GetValue("Telemetry:Enabled", true))
        {
            return builder;
        }

        var serviceName = builder.Configuration["Telemetry:ServiceName"] ?? "ai-companion2";
        var consoleExporter = builder.Configuration.GetValue("Telemetry:ConsoleExporter", false);
        var otlpExporter = builder.Configuration.GetValue("Telemetry:OtlpExporter", true);

        // OTLP sends telemetry to the local dashboard. Standard OTEL_EXPORTER_OTLP_*
        // environment variables can point the same app at another collector later.
        builder.Services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService(serviceName))
            .WithTracing(tracing =>
            {
                tracing
                    .AddAspNetCoreInstrumentation()
                    .AddHttpClientInstrumentation()
                    .AddSource(AiSourceName);

                if (otlpExporter) tracing.AddOtlpExporter();
                if (consoleExporter) tracing.AddConsoleExporter();
            })
            .WithMetrics(metrics =>
            {
                metrics
                    .AddAspNetCoreInstrumentation()
                    .AddHttpClientInstrumentation()
                    .AddMeter(AiSourceName)
                    .AddMeter(MemoryMetrics.MeterName);

                if (otlpExporter) metrics.AddOtlpExporter();
                if (consoleExporter) metrics.AddConsoleExporter();
            });

        // Existing ILogger messages gain trace IDs, so errors can be matched to requests.
        builder.Logging.AddOpenTelemetry(logging =>
        {
            logging.SetResourceBuilder(ResourceBuilder.CreateDefault().AddService(serviceName));
            logging.IncludeFormattedMessage = true;
            logging.IncludeScopes = true;

            if (otlpExporter) logging.AddOtlpExporter();
            if (consoleExporter) logging.AddConsoleExporter();
        });

        return builder;
    }
}
