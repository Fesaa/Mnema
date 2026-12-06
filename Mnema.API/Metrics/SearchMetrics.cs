using System;
using System.Diagnostics.Metrics;
using Mnema.Common.Metrics;
using Mnema.Models.Enums;

namespace Mnema.API.Metrics;

public sealed class SearchMetrics
{
    private readonly Histogram<double> _searchDuration;
    private readonly Histogram<double> _metadataSearchDuration;

    public SearchMetrics(IMeterFactory meterFactory)
    {
        var meter = meterFactory.Create(MnemaMetrics.MeterName);

        _searchDuration = meter.CreateHistogram("mnema.search.duration", unit: "s",
            description: "Duration of a content search against a provider, by provider and outcome",
            advice: new InstrumentAdvice<double> { HistogramBucketBoundaries = MnemaMetrics.RequestBuckets });

        _metadataSearchDuration = meter.CreateHistogram("mnema.metadata.search.duration", unit: "s",
            description: "Duration of a metadata search, by metadata provider and outcome",
            advice: new InstrumentAdvice<double> { HistogramBucketBoundaries = MnemaMetrics.RequestBuckets });
    }

    public void RecordSearch(Provider provider, Exception? exception, TimeSpan duration)
    {
        _searchDuration.Record(duration.TotalSeconds,
            MnemaMetrics.Tag("provider", provider), MnemaMetrics.Outcome(exception));
    }

    public void RecordMetadataSearch(MetadataProvider provider, Exception? exception, TimeSpan duration)
    {
        _metadataSearchDuration.Record(duration.TotalSeconds,
            MnemaMetrics.Tag("metadata_provider", provider), MnemaMetrics.Outcome(exception));
    }
}
