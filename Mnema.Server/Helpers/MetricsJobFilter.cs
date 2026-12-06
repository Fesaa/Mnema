using System.Diagnostics;
using Hangfire.Server;
using Mnema.Server.Metrics;

namespace Mnema.Server.Helpers;

public class MetricsJobFilter(JobMetrics jobMetrics) : IServerFilter
{
    private const string StartedKey = "mnema.metrics.started";

    public void OnPerforming(PerformingContext context)
    {
        context.Items[StartedKey] = Stopwatch.GetTimestamp();
    }

    public void OnPerformed(PerformedContext context)
    {
        if (!context.Items.TryGetValue(StartedKey, out var started) || started is not long startedTimestamp) return;

        var job = context.BackgroundJob.Job;
        var name = job == null ? "unknown" : $"{job.Type.Name}.{job.Method.Name}";

        jobMetrics.RecordJob(name, context.Exception, Stopwatch.GetElapsedTime(startedTimestamp));
    }
}
