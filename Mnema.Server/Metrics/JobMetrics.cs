using System;
using System.Collections.Generic;
using System.Diagnostics.Metrics;
using Mnema.Common.Metrics;

namespace Mnema.Server.Metrics;

public sealed class JobMetrics
{
    private readonly Histogram<double> _jobDuration;

    public JobMetrics(IMeterFactory meterFactory)
    {
        var meter = meterFactory.Create(MnemaMetrics.MeterName);

        _jobDuration = meter.CreateHistogram("mnema.job.duration", unit: "s",
            description: "Duration of a Hangfire job, by job and outcome",
            advice: new InstrumentAdvice<double> { HistogramBucketBoundaries = MnemaMetrics.JobBuckets });
    }

    public void RecordJob(string job, Exception? exception, TimeSpan duration)
    {
        _jobDuration.Record(duration.TotalSeconds,
            new KeyValuePair<string, object?>("job", job), MnemaMetrics.Outcome(exception));
    }
}
