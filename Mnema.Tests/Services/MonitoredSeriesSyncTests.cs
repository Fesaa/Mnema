using System;
using System.Collections.Generic;
using System.IO.Abstractions;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Hangfire;
using JetBrains.Annotations;
using Microsoft.Extensions.Logging;
using Mnema.API.Activities;
using Mnema.API.Connections;
using Mnema.API.Content.Downloads;
using Mnema.API.Content.Parsing;
using Mnema.API.Content.Scanning;
using Mnema.API.Data;
using Mnema.API.Metadata;
using Mnema.API.Monitoring;
using Mnema.API.Notifications;
using Mnema.Common;
using Mnema.Common.Exceptions;
using Mnema.Integrations.Kavita;
using Mnema.Models.DTOs.Content;
using Mnema.Models.Entities.Content;
using Mnema.Models.Enums;
using Mnema.Models.Internal;
using Mnema.Models.Publication;
using Mnema.Services;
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

    [Theory]
    [InlineData(1, MonitoredChapterStatus.Available)]
    [InlineData(2, MonitoredChapterStatus.Missing)]
    public void SyncChapters_FileWithoutVolume_OnlyMatchesTheOnlyVolume(int volumes, MonitoredChapterStatus expected)
    {
        var series = new MonitoredSeries { Title = "Series", BaseDir = string.Empty, Chapters = [], UnMatchedChapters = [] };
        var upstream = Enumerable.Range(1, volumes)
            .Select(i => new Chapter { Id = $"{i}", Title = string.Empty, VolumeMarker = $"{i}", ChapterMarker = string.Empty })
            .ToList();

        CreateService().SyncChapters(series, upstream,
            [new OnDiskContent { Path = "/base/Series/Series.epub", FileName = "Series.epub", Volume = string.Empty, Chapter = string.Empty }]);

        Assert.All(series.Chapters, c => Assert.Equal(expected, c.Status));
    }

    [Fact]
    public void SyncChapters_OnlyFileWithoutVolume_IsLinkedToTheOnlyVolume()
    {
        var series = new MonitoredSeries { Title = "Series", BaseDir = string.Empty, Chapters = [], UnMatchedChapters = [] };

        CreateService().SyncChapters(series,
            [new Chapter { Id = "1", Title = string.Empty, VolumeMarker = "1", ChapterMarker = string.Empty }],
            [new OnDiskContent { Path = "/base/Series/Series.epub", FileName = "Series.epub", Volume = string.Empty, Chapter = string.Empty }]);

        var chapter = Assert.Single(series.Chapters);
        Assert.Equal(MonitoredChapterStatus.Available, chapter.Status);
        Assert.Equal("/Series/Series.epub", chapter.FilePath);
        Assert.Empty(series.UnMatchedChapters);
    }

    [Fact]
    public void SyncChapters_OnlyFileWithOtherVolume_StaysUnmatched()
    {
        var series = new MonitoredSeries { Title = "Series", BaseDir = string.Empty, Chapters = [], UnMatchedChapters = [] };

        CreateService().SyncChapters(series,
            [new Chapter { Id = "1", Title = string.Empty, VolumeMarker = "1", ChapterMarker = string.Empty }],
            [new OnDiskContent { Path = "/base/Series/Series Vol. 2.epub", FileName = "Series Vol. 2.epub", Volume = "2", Chapter = string.Empty }]);

        Assert.Equal(MonitoredChapterStatus.Missing, Assert.Single(series.Chapters).Status);
        Assert.Equal("2", Assert.Single(series.UnMatchedChapters).Volume);
    }

    [Fact]
    public void SyncChapters_LockedChapter_IsMissingOnceBought()
    {
        var series = CreateSeries();
        var service = CreateService();

        service.SyncChapters(series, [LockedChapter()], []);
        var chapter = Assert.Single(series.Chapters);
        Assert.Equal(MonitoredChapterStatus.Locked, chapter.Status);
        Assert.Equal(400, chapter.Price);

        service.SyncChapters(series, [LockedChapter() with { IsLocked = false, Price = null }], []);
        Assert.Same(chapter, Assert.Single(series.Chapters));
        Assert.Equal(MonitoredChapterStatus.Missing, chapter.Status);
        Assert.Null(chapter.Price);
    }

    [Theory]
    [InlineData("cover.jpg", "thumbnail.jpg", "cover.jpg")]
    [InlineData(null, "thumbnail.jpg", "thumbnail.jpg")]
    [InlineData(null, null, null)]
    public void SyncChapters_ShowsTheThumbnail_WithoutACover(string? coverUrl, string? thumbnailUrl, string? expected)
    {
        var series = CreateSeries();

        CreateService().SyncChapters(series, [LockedChapter() with { CoverUrl = coverUrl, ThumbnailUrl = thumbnailUrl }], []);

        Assert.Equal(expected, Assert.Single(series.Chapters).CoverUrl);
    }

    [Fact]
    public void SyncChapters_LockedChapter_KeepsAvailableAndIgnored()
    {
        var onDisk = CreateSeries();
        CreateService().SyncChapters(onDisk, [LockedChapter()],
            [new OnDiskContent { Path = "/base/Series/Series Ch. 5.cbz", FileName = "Series Ch. 5.cbz", Volume = string.Empty, Chapter = "5" }]);
        Assert.Equal(MonitoredChapterStatus.Available, Assert.Single(onDisk.Chapters).Status);

        var ignored = CreateSeries();
        ignored.Chapters = [new MonitoredChapter { ExternalId = "5", Status = MonitoredChapterStatus.NotMonitored }];
        CreateService().SyncChapters(ignored, [LockedChapter()], []);
        Assert.Equal(MonitoredChapterStatus.NotMonitored, Assert.Single(ignored.Chapters).Status);
    }

    [Fact]
    public async Task RefreshMetadata_AsksForLockedChapters_WithoutSavingThatOnTheSeries()
    {
        var series = CreateSeries();
        series.Metadata = new MetadataBag();
        var resolver = Substitute.For<IMetadataResolver>();
        MetadataBag? used = null;
        resolver.ResolveSeriesAsync(Arg.Any<Provider>(), Arg.Do<MetadataBag>(m => used = m), Arg.Any<CancellationToken>())
            .Returns((Series?)null);

        await CreateService(UnitOfWorkWith(series), metadataResolver: resolver).RefreshMetadata(series.Id);

        Assert.NotNull(used);
        Assert.True(used.GetKey(RequestConstants.IncludeLockedChapters));
        Assert.Equal(series.Id, used.GetKey(RequestConstants.MonitoredSeriesId));
        Assert.False(series.Metadata.ContainsKey(RequestConstants.IncludeLockedChapters.Key));
    }

    private static Chapter LockedChapter() => new()
    {
        Id = "5", Title = "Episode 5", VolumeMarker = string.Empty, ChapterMarker = "5", IsLocked = true, Price = 400,
    };

    [Theory]
    [InlineData(Provider.Mangadex, "")]
    [InlineData(Provider.Nyaa, "123")]
    public async Task SearchForMissing_SeriesThatCannotBeSearched_Throws(Provider provider, string externalId)
    {
        var series = CreateSeries();
        series.Provider = provider;
        series.ExternalId = externalId;

        await Assert.ThrowsAsync<BadRequestException>(() => CreateService(UnitOfWorkWith(series)).SearchForMissing(series.Id));
    }

    [Fact]
    public async Task SetupNewSeries_ProviderCannotBeSearched_SkipsTheSearch()
    {
        var series = CreateSeries();
        series.Provider = Provider.Mangadex;
        series.ExternalId = string.Empty;
        series.Metadata = new MetadataBag();

        // Throws when it tries to search
        await CreateService(UnitOfWorkWith(series)).SetupNewSeries(series.Id, true);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SetupNewSeries_WithExternalId_AlwaysStartsTheDownload(bool searchForMissing)
    {
        var series = CreateSeries();
        series.Provider = Provider.Mangadex;
        series.ExternalId = "123";
        series.Metadata = new MetadataBag();
        var downloadService = Substitute.For<IDownloadService>();

        await CreateService(UnitOfWorkWith(series), downloadService).SetupNewSeries(series.Id, searchForMissing);

        await downloadService.Received(1).StartDownload(Arg.Is<DownloadRequestDto>(r => r.Id == "123"));
    }

    private static IUnitOfWork UnitOfWorkWith(MonitoredSeries series)
    {
        var unitOfWork = Substitute.For<IUnitOfWork>();
        unitOfWork.MonitoredSeriesRepository.GetById(series.Id, Arg.Any<MonitoredSeriesIncludes>(), Arg.Any<CancellationToken>()).Returns(series);
        return unitOfWork;
    }

    private static MonitoredSeriesService CreateService(IUnitOfWork? unitOfWork = null, IDownloadService? downloadService = null,
        IMetadataResolver? metadataResolver = null)
    {
        return new MonitoredSeriesService(
            Substitute.For<ILogger<MonitoredSeriesService>>(),
            Substitute.For<IScannerService>(),
            new ParserService(),
            downloadService ?? Substitute.For<IDownloadService>(),
            metadataResolver ?? Substitute.For<IMetadataResolver>(),
            new ApplicationConfiguration { BaseDir = "/base" },
            unitOfWork ?? Substitute.For<IUnitOfWork>(),
            Substitute.For<IServiceProvider>(),
            Substitute.For<IMessageService>(),
            Substitute.For<IConnectionService>(),
            Substitute.For<IMetadataService>(),
            Substitute.For<INamingService>(),
            Substitute.For<IChapterCombineService>(),
            new FileSystem(),
            Substitute.For<IKavitaApiClientFactory>(),
            Substitute.For<IActivityService>(),
            Substitute.For<IBackgroundJobClient>());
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
