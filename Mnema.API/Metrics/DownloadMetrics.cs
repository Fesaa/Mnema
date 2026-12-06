using System;
using System.Diagnostics.Metrics;
using Mnema.Common.Metrics;
using Mnema.Models.Entities.User;
using Mnema.Models.Enums;

namespace Mnema.API.Metrics;

public sealed class DownloadMetrics
{
    public const string ImageSuccess = "success";
    public const string ImageRetried = "retried";
    public const string ImageFailed = "failed";
    public const string ImageNoLease = "no_lease";

    private readonly Histogram<double> _downloadDuration;
    private readonly Histogram<double> _chapterDuration;
    private readonly Histogram<double> _metadataLoadDuration;
    private readonly Histogram<double> _cleanupDuration;
    private readonly Histogram<double> _imageConversionDuration;
    private readonly Counter<long> _images;

    public DownloadMetrics(IMeterFactory meterFactory)
    {
        var meter = meterFactory.Create(MnemaMetrics.MeterName);

        _downloadDuration = meter.CreateHistogram("mnema.download.duration", unit: "s",
            description: "Duration of a full download, from start to all chapters written, by provider and outcome",
            advice: new InstrumentAdvice<double> { HistogramBucketBoundaries = MnemaMetrics.JobBuckets });

        _chapterDuration = meter.CreateHistogram("mnema.download.chapter.duration", unit: "s",
            description: "Duration of downloading one chapter, by provider",
            advice: new InstrumentAdvice<double> { HistogramBucketBoundaries = MnemaMetrics.TaskBuckets });

        _metadataLoadDuration = meter.CreateHistogram("mnema.download.metadata_load.duration", unit: "s",
            description: "Duration of loading series info before a download can start, by provider and outcome",
            advice: new InstrumentAdvice<double> { HistogramBucketBoundaries = MnemaMetrics.TaskBuckets });

        _cleanupDuration = meter.CreateHistogram("mnema.download.cleanup.duration", unit: "s",
            description: "Duration of moving finished content into the library, by provider and outcome",
            advice: new InstrumentAdvice<double> { HistogramBucketBoundaries = MnemaMetrics.TaskBuckets });

        _imageConversionDuration = meter.CreateHistogram("mnema.image.conversion.duration", unit: "s",
            description: "Duration of writing one image to disk or stream, by target format",
            advice: new InstrumentAdvice<double> { HistogramBucketBoundaries = MnemaMetrics.RequestBuckets });

        _images = meter.CreateCounter<long>("mnema.download.images", unit: "{image}",
            description: "Image downloads, by provider and outcome");
    }

    public void RecordDownload(Provider provider, string outcome, TimeSpan duration)
    {
        _downloadDuration.Record(duration.TotalSeconds,
            MnemaMetrics.Tag("provider", provider), MnemaMetrics.Outcome(outcome));
    }

    public void RecordChapter(Provider provider, TimeSpan duration)
    {
        _chapterDuration.Record(duration.TotalSeconds, MnemaMetrics.Tag("provider", provider));
    }

    public void RecordMetadataLoad(Provider provider, string outcome, TimeSpan duration)
    {
        _metadataLoadDuration.Record(duration.TotalSeconds,
            MnemaMetrics.Tag("provider", provider), MnemaMetrics.Outcome(outcome));
    }

    public void RecordCleanup(Provider provider, Exception? exception, TimeSpan duration)
    {
        _cleanupDuration.Record(duration.TotalSeconds,
            MnemaMetrics.Tag("provider", provider), MnemaMetrics.Outcome(exception));
    }

    public void RecordImageConversion(ImageFormat format, TimeSpan duration)
    {
        _imageConversionDuration.Record(duration.TotalSeconds, MnemaMetrics.Tag("format", format));
    }

    public void RecordImage(Provider provider, string outcome)
    {
        _images.Add(1, MnemaMetrics.Tag("provider", provider), MnemaMetrics.Outcome(outcome));
    }
}
