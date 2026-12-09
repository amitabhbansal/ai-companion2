using System.Diagnostics.Metrics;


public static class MemoryMetrics
{
    public const string MeterName = "AICompanion2.Memory";

    private static readonly Meter Meter = new(MeterName);

    public static readonly Counter<long> ManagedCompleted = Meter.CreateCounter<long>("companion.memory.managed.completed");
    public static readonly Counter<long> ManagedFailures = Meter.CreateCounter<long>("companion.memory.managed.attempt_failures");
    public static readonly Gauge<long> ManagedPending = Meter.CreateGauge<long>("companion.memory.managed.pending");

    public static readonly Counter<long> IndexingCompleted =
        Meter.CreateCounter<long>(
            "companion.memory.indexing.completed",
            description: "Number of indexing jobs completed.");

    public static readonly Counter<long> IndexingAttemptFailures =
        Meter.CreateCounter<long>(
            "companion.memory.indexing.attempt_failures",
            description: "Number of failed indexing attempts.");

    public static readonly Histogram<double> IndexingDuration =
        Meter.CreateHistogram<double>(
            "companion.memory.indexing.duration",
            unit: "s",
            description: "Time spent processing an indexing attempt.");

    public static readonly Gauge<long> IndexingPending =
        Meter.CreateGauge<long>(
            "companion.memory.indexing.pending",
            description: "Number of unfinished, non-terminal indexing jobs.");
}
