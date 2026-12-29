using System;
using System.IO.Abstractions;
using System.Linq;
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
using Mnema.API.Notifications;
using Mnema.Integrations.Kavita;
using Mnema.Models.Entities;
using Mnema.Models.Entities.Content;
using Mnema.Models.Entities.User;
using Mnema.Models.Internal;
using Mnema.Services;
using NSubstitute;

namespace Mnema.Tests.Services;

[TestSubject(typeof(MonitoredSeriesService))]
public class MonitoredSeriesRenameTests
{
    [Fact]
    public void BuildRenamePlan_ProposesNewNameForWronglyNamedChapter()
    {
        var series = CreateSeries(
            Chapter("1", "1", "/Manga/Series/random name.cbz"));

        var plan = CreateService().BuildRenamePlan(series, Preferences);

        var rename = Assert.Single(plan);
        Assert.Equal("/Manga/Series/random name.cbz", rename.CurrentPath);
        Assert.Equal("/Manga/Series/Series Vol. 1 Ch. 0001.cbz", rename.NewPath);
        Assert.Equal(series.Chapters[0].Id, Assert.Single(rename.ChapterIds));
    }

    [Fact]
    public void BuildRenamePlan_SkipsCorrectlyNamedFiles()
    {
        var series = CreateSeries(
            Chapter("1", "1", "/Manga/Series/Series Vol. 1 Ch. 0001.cbz"));

        Assert.Empty(CreateService().BuildRenamePlan(series, Preferences));
    }

    [Fact]
    public void BuildRenamePlan_UsesTitleOverride()
    {
        var series = CreateSeries(
            Chapter("", "5", "/Manga/Series/ch5.cbz"));
        series.TitleOverride = "Override";

        var rename = Assert.Single(CreateService().BuildRenamePlan(series, Preferences));
        Assert.Equal("/Manga/Series/Override Ch. 0005.cbz", rename.NewPath);
    }

    [Fact]
    public void BuildRenamePlan_NamesCombinedFileAsVolume()
    {
        var series = CreateSeries(
            Chapter("2", "1", "/Manga/Series/combined.cbz"),
            Chapter("2", "2", "/Manga/Series/combined.cbz"));

        var rename = Assert.Single(CreateService().BuildRenamePlan(series, Preferences));
        Assert.Equal("/Manga/Series/Series Vol. 2.cbz", rename.NewPath);
        Assert.Equal(2, rename.ChapterIds.Count);
    }

    [Fact]
    public void BuildRenamePlan_SkipsFileSpanningMultipleVolumes()
    {
        var series = CreateSeries(
            Chapter("1", "1", "/Manga/Series/weird.cbz"),
            Chapter("2", "2", "/Manga/Series/weird.cbz"));

        Assert.Empty(CreateService().BuildRenamePlan(series, Preferences));
    }

    [Fact]
    public void BuildRenamePlan_IgnoresChaptersWithoutFile()
    {
        var series = CreateSeries(Chapter("1", "1", null));

        Assert.Empty(CreateService().BuildRenamePlan(series, Preferences));
    }

    [Fact]
    public void BuildRenamePlan_KeepsOneShotsUnique()
    {
        var series = CreateSeries(
            Chapter("", "", "/Manga/Series/a.cbz", "Extra"),
            Chapter("", "", "/Manga/Series/b.cbz", "Extra"));

        var plan = CreateService().BuildRenamePlan(series, Preferences);

        Assert.Equal(2, plan.Count);
        Assert.Equal(2, plan.Select(r => r.NewPath).Distinct().Count());
    }

    [Fact]
    public void BuildRenamePlan_RenamesUnMatchedFiles()
    {
        var series = CreateSeries();
        series.UnMatchedChapters =
        [
            new RawFile { Path = "/Manga/Series/Series 001 (2025) (Digital).cbz", Chapter = "1", Volume = "", SortOrder = 0 },
            new RawFile { Path = "/Manga/Series/Series Ch. 0002.cbz", Chapter = "2", Volume = "", SortOrder = 1 },
        ];

        var rename = Assert.Single(CreateService().BuildRenamePlan(series, Preferences));
        Assert.Equal("/Manga/Series/Series 001 (2025) (Digital).cbz", rename.CurrentPath);
        Assert.Equal("/Manga/Series/Series Ch. 0001.cbz", rename.NewPath);
        Assert.Empty(rename.ChapterIds);
    }

    [Fact]
    public void BuildRenamePlan_KeepsUnMatchedOneShotsUniqueWithMatchedFiles()
    {
        var series = CreateSeries(Chapter("", "", "/Manga/Series/a.cbz"));
        series.UnMatchedChapters =
        [
            new RawFile { Path = "/Manga/Series/b.cbz", SortOrder = 0 },
        ];

        var plan = CreateService().BuildRenamePlan(series, Preferences);

        Assert.Equal(2, plan.Count);
        Assert.Equal(2, plan.Select(r => r.NewPath).Distinct().Count());
    }

    private static MonitoredChapter Chapter(string volume, string chapter, string? filePath, string title = "")
    {
        return new MonitoredChapter
        {
            Id = Guid.NewGuid(),
            ExternalId = Guid.NewGuid().ToString(),
            Title = title,
            Summary = string.Empty,
            Volume = volume,
            Chapter = chapter,
            FilePath = filePath,
            Status = filePath == null ? MonitoredChapterStatus.Missing : MonitoredChapterStatus.Available,
        };
    }

    private static MonitoredSeries CreateSeries(params MonitoredChapter[] chapters)
    {
        return new MonitoredSeries
        {
            Id = Guid.NewGuid(),
            Title = "Series",
            BaseDir = "Manga",
            Chapters = [.. chapters],
            UnMatchedChapters = [],
        };
    }

    private static Preferences Preferences => new()
    {
        ImageFormat = ImageFormat.Upstream,
        CoverFallbackMethod = CoverFallbackMethod.First,
        BlackListedTags = [],
        WhiteListedTags = [],
        AgeRatingMappings = [],
        MetadataFieldMappings = [],
        #pragma warning disable CS0618
        ConvertToGenreList = [],
        TagMappings = [],
        #pragma warning restore CS0618
        PinSubscriptionTitles = false,
        ForceChapterOneCover = false,
        ImageFallbackStyles = [],
        ChapterFileFormat = INamingService.DefaultChapterFormat,
        OneShotFileFormat = INamingService.DefaultOneShotFormat,
        BookFileFormat = INamingService.DefaultBookFormat,
        LinkFilters = [],
    };

    private static MonitoredSeriesService CreateService()
    {
        var parser = new ParserService();

        return new MonitoredSeriesService(
            Substitute.For<ILogger<MonitoredSeriesService>>(),
            Substitute.For<IScannerService>(),
            parser,
            Substitute.For<IDownloadService>(),
            Substitute.For<IMetadataResolver>(),
            new ApplicationConfiguration { BaseDir = "/base" },
            Substitute.For<IUnitOfWork>(),
            Substitute.For<IServiceProvider>(),
            Substitute.For<IMessageService>(),
            Substitute.For<IConnectionService>(),
            Substitute.For<IMetadataService>(),
            new NamingService(Substitute.For<ILogger<NamingService>>(), parser),
            Substitute.For<IChapterCombineService>(),
            new FileSystem(),
            Substitute.For<IKavitaApiClientFactory>(),
            Substitute.For<IActivityService>(),
            Substitute.For<IBackgroundJobClient>());
    }
}
