using System;
using System.Collections.Generic;
using System.Diagnostics.Metrics;
using System.Linq;
using Mnema.Common.Metrics;
using Mnema.Models.Entities.Scanner;
using Mnema.Models.Enums;

namespace Mnema.API.Metrics;

public sealed class ImportMetrics
{
    public const string AcceptAuto = "auto";
    public const string AcceptManual = "manual";

    private readonly Histogram<double> _runDuration;
    private readonly Counter<long> _runResults;
    private readonly Counter<long> _runErrors;

    public ImportMetrics(IMeterFactory meterFactory)
    {
        var meter = meterFactory.Create(MnemaMetrics.MeterName);

        _runDuration = meter.CreateHistogram("mnema.import.run.duration", unit: "s",
            description: "Duration of an import run, by source and outcome",
            advice: new InstrumentAdvice<double> { HistogramBucketBoundaries = MnemaMetrics.JobBuckets });

        _runResults = meter.CreateCounter<long>("mnema.import.run.results", unit: "{result}",
            description: "Series found by import runs, by source, match confidence and initial status");

        _runErrors = meter.CreateCounter<long>("mnema.import.run.errors", unit: "{error}",
            description: "Errors recorded by import runs, by source and error type");
    }

    /// <summary>
    /// Records a run that ended, what it found and what went wrong
    /// </summary>
    public void RecordRun(ImportRun run, TimeSpan duration)
    {
        var source = MnemaMetrics.Tag("source", run.Source);

        _runDuration.Record(duration.TotalSeconds, source,
            MnemaMetrics.Outcome(run.Status == ImportRunStatus.Failed ? MnemaMetrics.Failed : MnemaMetrics.Success));

        foreach (var group in run.Results.GroupBy(r => (r.MatchConfidence, r.Status)))
        {
            _runResults.Add(group.Count(), source,
                MnemaMetrics.Tag("confidence", group.Key.MatchConfidence),
                MnemaMetrics.Tag("status", group.Key.Status));
        }

        foreach (var group in run.ImportRunErrors.GroupBy(e => e.Type))
        {
            _runErrors.Add(group.Count(), source, MnemaMetrics.Tag("type", group.Key));
        }
    }
}
