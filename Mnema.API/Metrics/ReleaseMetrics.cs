using System;
using System.Collections.Generic;
using System.Diagnostics.Metrics;
using Mnema.Common.Metrics;
using Mnema.Models.Enums;

namespace Mnema.API.Metrics;

public sealed class ReleaseMetrics
{
    public const string ResultNew = "new";
    public const string ResultKnown = "known";

    public const string DownloadStarted = "started";
    public const string DownloadFailed = "failed";

    public const string FilePicked = "picked";
    public const string FileOutscored = "outscored";
    public const string FileRejected = "rejected";
    public const string FileBelowMinimum = "below_minimum";
    public const string FileNoUpgrade = "no_upgrade";

    private readonly Histogram<double> _fetchDuration;
    private readonly Counter<long> _found;
    private readonly Counter<long> _downloads;
    private readonly Counter<long> _fileDecisions;
    private readonly Counter<long> _providerDisabled;

    public ReleaseMetrics(IMeterFactory meterFactory)
    {
        var meter = meterFactory.Create(MnemaMetrics.MeterName);

        _fetchDuration = meter.CreateHistogram("mnema.releases.fetch.duration", unit: "s",
            description: "Duration of fetching recently updated releases from a provider, by provider and outcome",
            advice: new InstrumentAdvice<double> { HistogramBucketBoundaries = MnemaMetrics.RequestBuckets });

        _found = meter.CreateCounter<long>("mnema.releases.found", unit: "{release}",
            description: "Releases found by the monitored series watcher and automatic searches, by provider and whether they were new");

        _downloads = meter.CreateCounter<long>("mnema.releases.downloads", unit: "{download}",
            description: "Downloads the monitored series watcher and automatic searches tried to start, by provider and outcome");

        _fileDecisions = meter.CreateCounter<long>("mnema.releases.file_decisions", unit: "{file}",
            description: "Files judged by a release profile, by provider and decision. Counted again every run they're still in the feed");

        _providerDisabled = meter.CreateCounter<long>("mnema.provider.auto_disabled", unit: "{event}",
            description: "Times a provider was disabled after too many consecutive failures");
    }

    public void RecordFetch(Provider provider, Exception? exception, TimeSpan duration)
    {
        _fetchDuration.Record(duration.TotalSeconds,
            MnemaMetrics.Tag("provider", provider), MnemaMetrics.Outcome(exception));
    }

    public void RecordFound(Provider provider, string result, int count)
    {
        _found.Add(count, MnemaMetrics.Tag("provider", provider), new KeyValuePair<string, object?>("result", result));
    }

    public void RecordDownload(Provider provider, string outcome)
    {
        _downloads.Add(1, MnemaMetrics.Tag("provider", provider), MnemaMetrics.Outcome(outcome));
    }

    public void RecordFileDecision(Provider provider, string decision)
    {
        _fileDecisions.Add(1, MnemaMetrics.Tag("provider", provider), new KeyValuePair<string, object?>("decision", decision));
    }

    public void RecordProviderDisabled(Provider provider)
    {
        _providerDisabled.Add(1, MnemaMetrics.Tag("provider", provider));
    }
}
