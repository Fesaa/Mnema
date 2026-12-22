using System;
using System.Collections.Generic;
using System.IO.Abstractions;
using System.Linq;
using JetBrains.Annotations;
using Microsoft.Extensions.Logging;
using Mnema.API.Activities;
using Mnema.API.Connections;
using Mnema.API.Content.Downloads;
using Mnema.API.Content.Parsing;
using Mnema.API.Content.Scanning;
using Mnema.API.Data;
using Mnema.API.Metadata;
using Mnema.API.Notifications;
using Mnema.Models.Entities.Content;
using Mnema.Models.Internal;
using Mnema.Models.Publication;
using Mnema.Services;
using Mnema.Integrations.Kavita;
using NSubstitute;

namespace Mnema.Tests.Services;

[TestSubject(typeof(MonitoredSeriesService))]
public class MonitoredSeriesSyncTests
{
    [Fact]
    public void SyncChapters_MarksEveryChapterInRangeAvailable()
    {
        var service = CreateService();

        var series = CreateSeries();

        var upstream = Enumerable.Range(1, 10)
            .Select(i => new Chapter
            {
                Id = i.ToString(),
                Title = $"Chapter {i}",
                VolumeMarker = "1",
                ChapterMarker = i.ToString(),
            })
            .ToList();

        var onDisk = new List<OnDiskContent>
        {
            new()
            {
                Path = "/base/Series/Series Vol. 1.cbz",
                FileName = "Series Vol. 1.cbz",
                Volume = "1",
                Chapter = "1-10",
            },
        };

        service.SyncChapters(series, upstream, onDisk);

        Assert.Equal(10, series.Chapters.Count);
        Assert.All(series.Chapters, chapter =>
        {
            Assert.Equal(MonitoredChapterStatus.Available, chapter.Status);
            Assert.Equal("/Series/Series Vol. 1.cbz", chapter.FilePath);
        });
        Assert.Empty(series.UnMatchedChapters);
    }

    [Fact]
    public void SyncChapters_MatchesFileWithVolumeMarker_ToLooseLeafChapter()
    {
        var service = CreateService();

        var series = CreateSeries();

        var upstream = new List<Chapter>
        {
            new()
            {
                Id = "1",
                Title = "Chapter 16.5",
                VolumeMarker = string.Empty,
                ChapterMarker = "16.5",
            },
        };

        var onDisk = new List<OnDiskContent>
        {
            new()
            {
                Path = "/base/Series/Series Vol. 4 Ch. 16.5.cbz",
                FileName = "Series Vol. 4 Ch. 16.5.cbz",
                Volume = "4",
                Chapter = "16.5",
            },
        };

        service.SyncChapters(series, upstream, onDisk);

        var chapter = Assert.Single(series.Chapters);
        Assert.Equal(MonitoredChapterStatus.Available, chapter.Status);
        Assert.Equal("/Series/Series Vol. 4 Ch. 16.5.cbz", chapter.FilePath);
        Assert.Empty(series.UnMatchedChapters);
    }

    private static MonitoredSeriesService CreateService()
    {
        return new MonitoredSeriesService(
            Substitute.For<ILogger<MonitoredSeriesService>>(),
            Substitute.For<IScannerService>(),
            new ParserService(),
            Substitute.For<IDownloadService>(),
            Substitute.For<IMetadataResolver>(),
            new ApplicationConfiguration { BaseDir = "/base" },
            Substitute.For<IUnitOfWork>(),
            Substitute.For<IServiceProvider>(),
            Substitute.For<IMessageService>(),
            Substitute.For<IConnectionService>(),
            Substitute.For<IMetadataService>(),
            Substitute.For<INamingService>(),
            Substitute.For<IChapterCombineService>(),
            new FileSystem(),
            Substitute.For<IKavitaApiClientFactory>(),
            Substitute.For<IActivityService>());
    }

    private static MonitoredSeries CreateSeries()
    {
        return new MonitoredSeries
        {
            Id = Guid.NewGuid(),
            Title = "Series",
            BaseDir = "Series",
            Chapters = [],
            UnMatchedChapters = [],
        };
    }
}
