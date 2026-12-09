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

    private readonly Histogram<double> _scanDuration;
    private readonly Counter<long> _scanResults;
    private readonly Counter<long> _scanErrors;
    private readonly Histogram<double> _acceptDuration;

    public ImportMetrics(IMeterFactory meterFactory)
    {
        var meter = meterFactory.Create(MnemaMetrics.MeterName);

        _scanDuration = meter.CreateHistogram("mnema.import.scan.duration", unit: "s",
            description: "Duration of an import scan, by source and outcome",
            advice: new InstrumentAdvice<double> { HistogramBucketBoundaries = MnemaMetrics.JobBuckets });

        _scanResults = meter.CreateCounter<long>("mnema.import.scan.results", unit: "{result}",
            description: "Series found by import scans, by source, match confidence and initial status");

        _scanErrors = meter.CreateCounter<long>("mnema.import.scan.errors", unit: "{error}",
            description: "Errors recorded by import scans, by source and error type");

        _acceptDuration = meter.CreateHistogram("mnema.import.accept.duration", unit: "s",
            description: "Duration of accepting an import result as a monitored series, by mode (auto/manual) and outcome",
            advice: new InstrumentAdvice<double> { HistogramBucketBoundaries = MnemaMetrics.RequestBuckets });
    }

    /// <summary>
    /// Records a scan that ended, what it found and what went wrong
    /// </summary>
    public void RecordScan(ImportScan scan, TimeSpan duration)
    {
        var source = MnemaMetrics.Tag("source", scan.Source);

        _scanDuration.Record(duration.TotalSeconds, source,
            MnemaMetrics.Outcome(scan.Status == ImportScanStatus.Failed ? MnemaMetrics.Failed : MnemaMetrics.Success));

        foreach (var group in scan.Results.GroupBy(r => (r.MatchConfidence, r.Status)))
        {
            _scanResults.Add(group.Count(), source,
                MnemaMetrics.Tag("confidence", group.Key.MatchConfidence),
                MnemaMetrics.Tag("status", group.Key.Status));
        }

        foreach (var group in scan.ImportErrors.GroupBy(e => e.Type))
        {
            _scanErrors.Add(group.Count(), source, MnemaMetrics.Tag("type", group.Key));
        }
    }

    public void RecordAccept(string mode, Exception? exception, TimeSpan duration)
    {
        _acceptDuration.Record(duration.TotalSeconds,
            new KeyValuePair<string, object?>("mode", mode), MnemaMetrics.Outcome(exception));
    }
}
