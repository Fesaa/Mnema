using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Mnema.API.Connections;
using Mnema.API.Content.Downloads;
using Mnema.API.Content.Releases;
using Mnema.API.Content.Scanning;
using Mnema.Common;
using Mnema.Common.Extensions;
using Mnema.Database;
using Mnema.Models.DTOs.Content;
using Mnema.Models.Entities.Content;
using Mnema.Models.Enums;
using Mnema.Services;
using Mnema.Services.Parsing;
using Mnema.Services.Releases;
using Mnema.Tests.Common;
using NSubstitute;
using Xunit.Abstractions;

namespace Mnema.Tests.Services.Releases;

public class TorrentReleaseHandlerTests(ITestOutputHelper testOutputHelper) : DatabaseTests(testOutputHelper)
{
    private readonly IDownloadService _downloadService = Substitute.For<IDownloadService>();
    private readonly IScannerService _scannerService = Substitute.For<IScannerService>();
    private readonly List<DownloadRequestDto> _started = [];

    private SqliteMnemaDataContext _ctx = null!;
    private TorrentReleaseHandler _handler = null!;

    [Fact]
    public async Task MissingVolume_StartsDownloadWithOnlyWantedFiles()
    {
        await CreateHandler();
        var series = await AddSeries("Spice and Wolf", ("1", MonitoredChapterStatus.Available), ("2", MonitoredChapterStatus.Missing));

        var result = await Handle([Torrent("a", "Spice and Wolf v01-02", "Spice and Wolf Vol. 1.cbz", "Spice and Wolf Vol. 2.cbz")], series);

        Assert.Equal(new ReleaseHandlerResult(1, 0), result);
        Assert.Equal(["Spice and Wolf Vol. 2.cbz"], Assert.Single(_started).SourcePaths!);
    }

    [Fact]
    public async Task NoTitleMatch_DoesNotOpenTheTorrent()
    {
        await CreateHandler();
        var series = await AddSeries("Spice and Wolf", ("1", MonitoredChapterStatus.Missing));

        var result = await Handle([Torrent("a", "Another Series v01", "Another Series Vol. 1.cbz")], series);

        Assert.Equal(new ReleaseHandlerResult(0, 0), result);
        await _scannerService.DidNotReceiveWithAnyArgs().ParseTorrentFile(default!, default);
    }

    [Theory]
    [InlineData("Spice and Wolf Vol. 1.epub", MonitoredChapterStatus.Missing)]
    [InlineData("Spice and Wolf Vol. 1.cbz", MonitoredChapterStatus.Available)]
    [InlineData("Spice and Wolf Vol. 1.cbz", MonitoredChapterStatus.NotMonitored)]
    public async Task NothingWanted_IsSkipped(string fileName, MonitoredChapterStatus status)
    {
        await CreateHandler();
        var series = await AddSeries("Spice and Wolf", ("1", status));

        Assert.Equal(new ReleaseHandlerResult(0, 0), await Handle([Torrent("a", "Spice and Wolf v01", fileName)], series));
    }

    [Theory]
    [InlineData("Spice and Wolf Ch. 5.cbz", false, 0)]
    [InlineData("Spice and Wolf Ch. 5.cbz", true, 1)]
    [InlineData("Spice and Wolf Vol. 1 Ch. 5.cbz", false, 0)]
    [InlineData("Spice and Wolf v01 c001-006.cbz", false, 1)]
    [InlineData("Spice and Wolf c001-006.cbz", false, 0)]
    [InlineData("Spice and Wolf Vol. 1.cbz", false, 1)]
    [InlineData("Spice and Wolf.cbz", false, 1)]
    public async Task Chapters_NeedToBeAllowed(string fileName, bool allowed, int started)
    {
        await CreateHandler();
        var series = await AddSeries("Spice and Wolf");
        series[0].Metadata.SetKey(RequestConstants.AllowChapterDownloads, allowed);

        Assert.Equal(new ReleaseHandlerResult(started, 0), await Handle([Torrent("a", "Spice and Wolf", fileName)], series));
    }

    [Fact]
    public async Task SameVolumeTwice_IsOnlyDownloadedOnce()
    {
        await CreateHandler();
        var series = await AddSeries("Spice and Wolf", ("1", MonitoredChapterStatus.Missing), ("2", MonitoredChapterStatus.Missing));

        await Handle([
            Torrent("a", "Spice and Wolf v01 (Oak)", "Spice and Wolf Vol. 1 (Oak).cbz"),
            Torrent("b", "Spice and Wolf v01 (Ushi)", "Spice and Wolf Vol. 1 (Ushi).cbz"),
        ], series);
        Assert.Equal("a", Assert.Single(_started).Id);

        // Still downloading on the next run
        await Handle([Torrent("c", "Spice and Wolf v01-02", "Spice and Wolf Vol. 1.cbz", "Spice and Wolf Vol. 2.cbz")], series);
        Assert.Equal(["Spice and Wolf Vol. 2.cbz"], _started[1].SourcePaths!);

        await Handle([Torrent("d", "Spice and Wolf v02", "Spice and Wolf Vol. 2 (Ushi).cbz")], series);
        Assert.Equal(2, _started.Count);
    }

    [Fact]
    public async Task BrokenTorrent_DoesNotStopTheOthers()
    {
        await CreateHandler();
        var series = await AddSeries("Spice and Wolf", ("1", MonitoredChapterStatus.Missing));
        var broken = Torrent("a", "Spice and Wolf v01");
        _scannerService.ParseTorrentFile(broken.DownloadUrl, Arg.Any<CancellationToken>())
            .Returns(Task.FromException<ParsedTorrentInfo>(new Exception("boom")));

        var result = await Handle([broken, Torrent("b", "Spice and Wolf v01", "Spice and Wolf Vol. 1.cbz")], series);

        Assert.Equal(new ReleaseHandlerResult(1, 1), result);
        Assert.Equal("b", (await _ctx.AcquiredReleases.SingleAsync()).ReleaseId);
    }

    [Fact]
    public async Task GroupedRelease_DownloadsEverySeries_AndSkipsKnownOnes()
    {
        await CreateHandler();
        var wolf = await AddSeries("Spice and Wolf", ("1", MonitoredChapterStatus.Missing));
        var blue = await AddSeries("Blue Period", ("1", MonitoredChapterStatus.Missing));
        var pack = Torrent("a", "Weekly Updates", "Spice and Wolf Vol. 1.cbz", "Blue Period Vol. 1.cbz", "Another Series Vol. 1.cbz");
        pack.IsGroupedRelease = true;

        var result = await Handle([pack], [.. wolf, .. blue]);

        Assert.Equal(new ReleaseHandlerResult(2, 0), result);
        Assert.All(_started, d => Assert.Equal("a", d.Id));
        Assert.All(_started, d => Assert.Single(d.SourcePaths!));
        Assert.Equal(["a#blueperiod", "a#spiceandwolf"], await _ctx.AcquiredReleases.Select(r => r.ReleaseId).OrderBy(r => r).ToListAsync());

        await _ctx.AcquiredFiles.ExecuteDeleteAsync();
        Assert.Equal(new ReleaseHandlerResult(0, 0), await Handle([pack], [.. wolf, .. blue]));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Profile_PicksTheBestRelease_WhateverTheFeedOrder(bool reversed)
    {
        await CreateHandler();
        var profile = await AddProfile(true);
        var series = await AddSeries("Spice and Wolf", ("1", MonitoredChapterStatus.Missing));

        List<FeedRelease> releases =
        [
            Torrent("jxl", "Spice and Wolf v01", "Spice and Wolf Vol. 1 (Oak-JXL).cbz"),
            Torrent("none", "Spice and Wolf v01", "Spice and Wolf Vol. 1.cbz"),
            Torrent("oak", "Spice and Wolf v01", "Spice and Wolf Vol. 1 (Oak).cbz"),
        ];
        if (reversed) releases.Reverse();

        Assert.Equal(new ReleaseHandlerResult(1, 0), await Handle(releases, series));
        Assert.Equal("oak", Assert.Single(_started).Id);

        var acquired = await _ctx.AcquiredReleases.Include(r => r.Files).SingleAsync();
        Assert.Equal(profile, acquired.ReleaseProfileId);
        Assert.Equal(30, acquired.Files.Single().ScoreAtGrab);
    }

    [Fact]
    public async Task Profile_PicksPerFile()
    {
        await CreateHandler();
        await AddProfile(true);
        var series = await AddSeries("Spice and Wolf", ("1", MonitoredChapterStatus.Missing), ("2", MonitoredChapterStatus.Missing));

        await Handle([
            Torrent("pack", "Spice and Wolf v01-02", "Spice and Wolf Vol. 1.cbz", "Spice and Wolf Vol. 1 (Oak).cbz", "Spice and Wolf Vol. 2.cbz"),
            Torrent("single", "Spice and Wolf v02", "Spice and Wolf Vol. 2 (Oak).cbz"),
        ], series);

        Assert.Equal(["Spice and Wolf Vol. 1 (Oak).cbz"], _started.Single(d => d.Id == "pack").SourcePaths!);
        Assert.Equal(["Spice and Wolf Vol. 2 (Oak).cbz"], _started.Single(d => d.Id == "single").SourcePaths!);
    }

    [Fact]
    public async Task Profile_OfTheSeries_IsUsedOverTheDefault()
    {
        await CreateHandler();
        await AddProfile(true);
        var own = await AddProfile(false);
        var series = await AddSeries("Spice and Wolf", ("1", MonitoredChapterStatus.Missing));
        var release = Torrent("jxl", "Spice and Wolf v01", "Spice and Wolf Vol. 1 (Oak-JXL).cbz");

        Assert.Equal(new ReleaseHandlerResult(0, 0), await Handle([release], series));

        series[0].ReleaseProfileId = own;
        Assert.Equal(new ReleaseHandlerResult(1, 0), await Handle([release], series));
    }

    [Fact]
    public async Task BelowMinimumScore_IsSkipped()
    {
        await CreateHandler();
        await AddProfile(true, 30);
        var series = await AddSeries("Spice and Wolf", ("1", MonitoredChapterStatus.Missing));

        Assert.Equal(new ReleaseHandlerResult(0, 0), await Handle([Torrent("a", "Spice and Wolf v01", "Spice and Wolf Vol. 1.cbz")], series));
        Assert.Equal(new ReleaseHandlerResult(1, 0), await Handle([Torrent("b", "Spice and Wolf v01", "Spice and Wolf Vol. 1 (Oak).cbz")], series));
    }

    [Fact]
    public async Task SameScore_PrefersMoreVolumes_ThenSeeders()
    {
        await CreateHandler();
        var series = await AddSeries("Spice and Wolf", ("1", MonitoredChapterStatus.Missing), ("2", MonitoredChapterStatus.Missing));
        var few = Torrent("few", "Spice and Wolf v01-02", "Spice and Wolf Vol. 1.cbz", "Spice and Wolf Vol. 2.cbz");
        var many = Torrent("many", "Spice and Wolf v01-02", "Spice and Wolf Vol. 1.cbz", "Spice and Wolf Vol. 2.cbz");
        var single = Torrent("single", "Spice and Wolf v01", "Spice and Wolf Vol. 1.cbz");
        (few.Seeders, many.Seeders, single.Seeders) = (1, 5, 100);

        await Handle([single, few, many], series);

        Assert.Equal("many", Assert.Single(_started).Id);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SameScore_PrefersOneCompleteRelease_OverSeveralParts(bool reversed)
    {
        await CreateHandler();
        var series = await AddSeries("Spice and Wolf", [.. Enumerable.Range(1, 9).Select(i => (i.ToString(), MonitoredChapterStatus.Missing))]);
        List<FeedRelease> releases =
        [
            Torrent("1-6", "Spice and Wolf v01-06", [.. Enumerable.Range(1, 6).Select(i => $"Spice and Wolf Vol. {i}.cbz")]),
            Torrent("7", "Spice and Wolf v07", "Spice and Wolf Vol. 7.cbz"),
            Torrent("8", "Spice and Wolf v08", "Spice and Wolf Vol. 8.cbz"),
            Torrent("9", "Spice and Wolf v09", "Spice and Wolf Vol. 9.cbz"),
            Torrent("1-9", "Spice and Wolf v01-09", [.. Enumerable.Range(1, 9).Select(i => $"Spice and Wolf Vol. {i}.cbz")]),
        ];
        if (reversed) releases.Reverse();

        await Handle(releases, series);

        Assert.Equal("1-9", Assert.Single(_started).Id);
    }

    [Fact]
    public async Task SameScoreAndVolumes_PrefersNewest_OverSeeders()
    {
        await CreateHandler();
        var series = await AddSeries("Spice and Wolf", ("1", MonitoredChapterStatus.Missing));
        var old = Torrent("old", "Spice and Wolf v01", "Spice and Wolf Vol. 1.cbz");
        var recent = Torrent("recent", "Spice and Wolf v01", "Spice and Wolf Vol. 1.cbz");
        (old.ReleaseDate, recent.ReleaseDate) = (new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc), new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        (old.Seeders, recent.Seeders) = (100, 1);

        await Handle([old, recent], series);

        Assert.Equal("recent", Assert.Single(_started).Id);
    }

    [Fact]
    public async Task BestReleaseFails_NextOneIsDownloaded()
    {
        await CreateHandler();
        await AddProfile(true);
        var series = await AddSeries("Spice and Wolf", ("1", MonitoredChapterStatus.Missing));
        _downloadService.StartDownload(Arg.Is<DownloadRequestDto>(d => d.Id == "oak")).Returns(Task.FromException(new Exception("boom")));

        var result = await Handle([
            Torrent("oak", "Spice and Wolf v01", "Spice and Wolf Vol. 1 (Oak).cbz"),
            Torrent("none", "Spice and Wolf v01", "Spice and Wolf Vol. 1.cbz"),
        ], series);

        Assert.Equal(new ReleaseHandlerResult(1, 1), result);
        Assert.Equal("none", (await _ctx.AcquiredReleases.SingleAsync()).ReleaseId);
    }

    [Theory]
    // Oak is worth 30
    [InlineData("Spice and Wolf Vol. 1.cbz", "Spice and Wolf Vol. 1 (Oak).cbz", true, 100, true)]
    [InlineData("Spice and Wolf Vol. 1.cbz", "Spice and Wolf Vol. 1 (Ushi).cbz", true, 100, false)]
    [InlineData("Spice and Wolf Vol. 1 (Oak).cbz", "Spice and Wolf Vol. 1 (Oak).cbz", true, 100, false)]
    [InlineData("Spice and Wolf Vol. 1.cbz", "Spice and Wolf Vol. 1 (Oak).cbz", true, 0, false)]
    [InlineData("Spice and Wolf Vol. 1.cbz", "Spice and Wolf Vol. 1 (Oak).cbz", false, 100, false)]
    [InlineData("Spice and Wolf Vol. 1 (Oak-JXL).cbz", "Spice and Wolf Vol. 1.cbz", true, 0, true)]
    [InlineData(null, "Spice and Wolf Vol. 1 (Oak).cbz", true, 100, false)]
    public async Task Upgrades_OnlyBetterFiles(string? current, string offered, bool enabled, int until, bool upgraded)
    {
        await CreateHandler();
        await AddProfile(true, upgradesEnabled: enabled, upgradeUntil: until);
        var series = await AddSeries("Spice and Wolf", ("1", MonitoredChapterStatus.Available));
        SetFile(series[0].Chapters[0], "Manga/v1.cbz", current);

        var result = await Handle([Torrent("a", "Spice and Wolf v01", offered)], series);

        Assert.Equal(new ReleaseHandlerResult(upgraded ? 1 : 0, 0), result);
        if (upgraded) Assert.Equal([offered], _started.Single().UpgradePaths);
    }

    [Fact]
    public async Task Upgrade_ThatWouldLoseAnotherVolume_IsSkipped()
    {
        await CreateHandler();
        await AddProfile(true, upgradesEnabled: true, upgradeUntil: 100);
        var series = await AddSeries("Spice and Wolf", ("1", MonitoredChapterStatus.Available), ("2", MonitoredChapterStatus.Available));
        foreach (var chapter in series[0].Chapters)
            SetFile(chapter, "Manga/v1-2.cbz", "Spice and Wolf Vol. 1.cbz");

        Assert.Equal(new ReleaseHandlerResult(0, 0),
            await Handle([Torrent("a", "Spice and Wolf v01", "Spice and Wolf Vol. 1 (Oak).cbz")], series));
    }

    [Fact]
    public async Task MissingAndUpgrade_OnlyMarksTheUpgrade()
    {
        await CreateHandler();
        await AddProfile(true, upgradesEnabled: true, upgradeUntil: 100);
        var series = await AddSeries("Spice and Wolf", ("1", MonitoredChapterStatus.Available), ("2", MonitoredChapterStatus.Missing));
        SetFile(series[0].Chapters[0], "Manga/v1.cbz", "Spice and Wolf Vol. 1.cbz");

        await Handle([Torrent("a", "Spice and Wolf v01-02", "Spice and Wolf Vol. 1 (Oak).cbz", "Spice and Wolf Vol. 2 (Oak).cbz")], series);

        var request = Assert.Single(_started);
        Assert.Equal(2, request.SourcePaths!.Count);
        Assert.Equal(["Spice and Wolf Vol. 1 (Oak).cbz"], request.UpgradePaths);
    }

    [Theory]
    [InlineData(MonitoredChapterStatus.Missing, 1)]
    [InlineData(MonitoredChapterStatus.Upcoming, 1)]
    [InlineData(MonitoredChapterStatus.Available, 0)]
    [InlineData(MonitoredChapterStatus.NotMonitored, 0)]
    public async Task AutomaticSearch_SkipsUpgradesAndUnknownVolumes(MonitoredChapterStatus status, int started)
    {
        await CreateHandler();
        await AddProfile(true, upgradesEnabled: true, upgradeUntil: 100);
        var series = await AddSeries("Spice and Wolf", ("1", status), ("2", MonitoredChapterStatus.Available));
        SetFile(series[0].Chapters[1], "Manga/v2.cbz", "Spice and Wolf Vol. 2.cbz");
        var pack = Torrent("a", "Spice and Wolf v01-03", "Spice and Wolf Vol. 1 (Oak).cbz", "Spice and Wolf Vol. 2 (Oak).cbz", "Spice and Wolf Vol. 3 (Oak).cbz");

        Assert.Equal(new ReleaseHandlerResult(started, 0), await Handle([pack], series, AcquisitionOrigin.Search));
        Assert.All(_started, d => Assert.Equal(["Spice and Wolf Vol. 1 (Oak).cbz"], d.SourcePaths!));
    }

    [Theory]
    [InlineData(AcquisitionOrigin.Feed)]
    [InlineData(AcquisitionOrigin.Search)]
    public async Task NoKnownChapters_DownloadsWhatIsNotOnDisk_WithoutUpgrades(AcquisitionOrigin origin)
    {
        await CreateHandler();
        await AddProfile(true, upgradesEnabled: true, upgradeUntil: 100);
        var series = await AddSeries("Spice and Wolf");
        series[0].Metadata.SetKey(RequestConstants.AllowChapterDownloads, true);
        series[0].UnMatchedChapters = [new RawFile { Path = "Manga/c5.cbz", Chapter = "5" }];

        var result = await Handle([
            Torrent("a", "Spice and Wolf", "Spice and Wolf Ch. 5 (Oak).cbz", "Spice and Wolf Ch. 6.cbz"),
            Torrent("b", "Spice and Wolf", "Spice and Wolf Ch. 5 (Oak).cbz"),
        ], series, origin);

        Assert.Equal(new ReleaseHandlerResult(1, 0), result);
        var request = Assert.Single(_started);
        Assert.Equal(["Spice and Wolf Ch. 6.cbz"], request.SourcePaths!);
        Assert.Empty(request.UpgradePaths);
    }

    [Fact]
    public async Task AutomaticSearch_ChapterDoesNotCompleteAVolume()
    {
        await CreateHandler();
        var series = await AddSeries("Spice and Wolf", ("1", MonitoredChapterStatus.Missing));
        series[0].Metadata.SetKey(RequestConstants.AllowChapterDownloads, true);
        series[0].Chapters[0].ChapterMarker = string.Empty;

        Assert.Equal(new ReleaseHandlerResult(0, 0), await Handle([Torrent("a", "Spice and Wolf", "Spice and Wolf Vol. 1 Ch. 5.cbz")], series, AcquisitionOrigin.Search));
    }

    [Theory]
    [InlineData(AcquisitionOrigin.Feed)]
    [InlineData(AcquisitionOrigin.Search)]
    public async Task StandaloneWithoutVolume_IsDownloadedOnce(AcquisitionOrigin origin)
    {
        await CreateHandler();
        var series = await AddSeries("Spice and Wolf", ("1", MonitoredChapterStatus.Missing));

        await Handle([
            Torrent("a", "Spice and Wolf [Yen Press] [Stick]", "Spice and Wolf [Yen Press] [Stick].cbz", "Spice and Wolf.cbz"),
            Torrent("b", "Spice and Wolf v01", "Spice and Wolf Vol. 1.cbz"),
        ], series, origin);

        Assert.Single(Assert.Single(_started).SourcePaths!);
        Assert.Equal(origin, (await _ctx.AcquiredReleases.SingleAsync()).Origin);
    }

    [Theory]
    [InlineData(AcquisitionOrigin.Feed)]
    [InlineData(AcquisitionOrigin.Search)]
    public async Task FileWithoutVolume_IsNotTheOnlyVolumeWithOtherFiles(AcquisitionOrigin origin)
    {
        await CreateHandler();
        var series = await AddSeries("Spice and Wolf", ("1", MonitoredChapterStatus.Missing));

        await Handle([Torrent("a", "Spice and Wolf v01", "Extras.cbz", "Spice and Wolf Vol. 1.cbz")], series, origin);

        Assert.Equal(["Spice and Wolf Vol. 1.cbz"], Assert.Single(_started).SourcePaths!);
    }

    [Fact]
    public async Task FileWithoutVolume_IsTheOnlyVolumeWhenAlone()
    {
        await CreateHandler();
        var series = await AddSeries("Spice and Wolf", ("1", MonitoredChapterStatus.Missing));

        await Handle([Torrent("a", "Spice and Wolf", "Spice and Wolf.cbz", "Spice and Wolf.epub")], series, AcquisitionOrigin.Search);

        Assert.Equal(["Spice and Wolf.cbz"], Assert.Single(_started).SourcePaths!);
    }

    [Theory]
    [InlineData("", "Spice and Wolf", 1)]
    [InlineData("Holo", "Spice and Wolf", 0)]
    [InlineData("Holo", "Holo", 1)]
    public async Task AutomaticSearch_OnlyMatchesTheTitleWithoutOverride(string titleOverride, string releaseTitle, int started)
    {
        await CreateHandler();
        var series = await AddSeries("Spice and Wolf", ("1", MonitoredChapterStatus.Missing));
        series[0].TitleOverride = titleOverride;
        series[0].SearchTitles = [];

        await Handle([Torrent("a", $"{releaseTitle} v01", $"{releaseTitle} Vol. 1.cbz")], series, AcquisitionOrigin.Search);

        Assert.Equal(started, _started.Count);
    }

    [Fact]
    public async Task Open_ReturnsOnlyFilesOfSeries_WithoutDownloading()
    {
        await CreateHandler();
        var series = await AddSeries("Spice and Wolf", ("1", MonitoredChapterStatus.NotMonitored), ("2", MonitoredChapterStatus.Missing));
        var pack = Grouped("a", "Spice and Wolf Vol. 1.cbz", "Spice and Wolf Vol. 2.cbz", "Blue Period Vol. 1.cbz");
        var other = Torrent("b", "Blue Period v01", "Blue Period Vol. 1.cbz");

        var result = await _handler.Open([pack, other, Grouped("c", "Blue Period Vol. 2.cbz")], series[0], CancellationToken.None);

        var files = Assert.Single(result.Releases).Files;
        Assert.Equal("Spice and Wolf Vol. 2.cbz", Assert.Single(files).Path);
        Assert.Equal("2|", files[0].Claim);
        await _scannerService.DidNotReceive().ParseTorrentFile(other.DownloadUrl, Arg.Any<CancellationToken>());
        Assert.Empty(_started);
        Assert.False(await _ctx.AcquiredReleases.AnyAsync());
    }

    [Fact]
    public async Task Open_ScoresFiles_WithoutRejected()
    {
        await CreateHandler();
        await AddProfile(true);
        var series = await AddSeries("Spice and Wolf", ("1", MonitoredChapterStatus.Missing));

        var result = await _handler.Open([
            Torrent("a", "Spice and Wolf", "Spice and Wolf Vol. 1 (Ushi).cbz", "Spice and Wolf Vol. 1 (JXL).cbz"),
            Torrent("b", "Spice and Wolf", "Spice and Wolf Vol. 1 (Oak).cbz"),
        ], series[0], CancellationToken.None);

        Assert.Equal([0, 30], result.Releases.SelectMany(r => r.Files).Select(f => f.Score));
    }

    [Fact]
    public async Task Open_BrokenTorrent_KeepsTheOthers()
    {
        await CreateHandler();
        var series = await AddSeries("Spice and Wolf", ("1", MonitoredChapterStatus.Missing));
        var broken = Torrent("a", "Spice and Wolf v01");
        _scannerService.ParseTorrentFile(broken.DownloadUrl, Arg.Any<CancellationToken>())
            .Returns(Task.FromException<ParsedTorrentInfo>(new Exception("boom")));

        var result = await _handler.Open([broken, Torrent("b", "Spice and Wolf v01", "Spice and Wolf Vol. 1.cbz")], series[0], CancellationToken.None);

        Assert.Equal(1, result.Failed);
        Assert.Equal("b", Assert.Single(result.Releases).Release.ReleaseId);
    }

    [Fact]
    public async Task Download_PassesOnlySelectedFiles_OfEveryRelease()
    {
        await CreateHandler();
        var series = await AddSeries("Spice and Wolf", ("1", MonitoredChapterStatus.Missing), ("2", MonitoredChapterStatus.Missing), ("3", MonitoredChapterStatus.Missing));
        series[0].MangaBakaId = "1";
        var pack = Grouped("a", "Spice and Wolf Vol. 1.cbz", "Spice and Wolf Vol. 2.cbz", "Blue Period Vol. 1.cbz");
        var single = Torrent("b", "Spice and Wolf v03", "Spice and Wolf Vol. 3.cbz");

        var result = await _handler.Download([Pick(pack, "Spice and Wolf Vol. 2.cbz"), Pick(single, "Spice and Wolf Vol. 3.cbz")],
            series[0], CancellationToken.None);

        Assert.Equal(new ReleaseHandlerResult(2, 0), result);
        Assert.Equal(["a", "b"], _started.Select(r => r.Id));
        Assert.Equal(["Spice and Wolf Vol. 2.cbz"], _started[0].SourcePaths!);
        Assert.Equal(["Spice and Wolf Vol. 3.cbz"], _started[1].SourcePaths!);
        Assert.Equal([true, false], _started.Select(r => r.Metadata.GetKey(RequestConstants.IsGroupedDownload)));
        Assert.All(await _ctx.AcquiredReleases.ToListAsync(), r => Assert.Equal(AcquisitionOrigin.Manual, r.Origin));

        // Claimed by the download that was just started
        var opened = await _handler.Open([pack], series[0], CancellationToken.None);
        Assert.Equal(["Spice and Wolf Vol. 1.cbz"], opened.Releases[0].Files.Select(f => f.Path));
    }

    [Fact]
    public async Task Download_UnavailableFile_IsNotStarted()
    {
        await CreateHandler();
        var series = await AddSeries("Spice and Wolf", ("1", MonitoredChapterStatus.Missing));
        var pack = Grouped("a", "Spice and Wolf Vol. 1.cbz", "Blue Period Vol. 1.cbz");

        var result = await _handler.Download([Pick(pack, "Blue Period Vol. 1.cbz")], series[0], CancellationToken.None);

        Assert.Equal(new ReleaseHandlerResult(0, 1), result);
        Assert.Empty(_started);
    }

    [Fact]
    public async Task Download_SameVolumeFromTwoReleases_StartsOne()
    {
        await CreateHandler();
        var series = await AddSeries("Spice and Wolf", ("1", MonitoredChapterStatus.Missing));
        const string file = "Spice and Wolf Vol. 1.cbz";

        var result = await _handler.Download(
            [Pick(Torrent("a", "Spice and Wolf", file), file), Pick(Torrent("b", "Spice and Wolf", file), file)], series[0], CancellationToken.None);

        Assert.Equal(new ReleaseHandlerResult(1, 1), result);
        Assert.Single(_started);
    }

    private static DownloadReleaseDto Pick(FeedRelease release, params string[] paths) => new() { Release = release, Paths = [.. paths] };

    private FeedRelease Grouped(string hash, params string[] files)
    {
        var release = Torrent(hash, "Weekly Updates", files);
        release.IsGroupedRelease = true;
        return release;
    }

    private static void SetFile(MonitoredChapterSlimDto chapter, string path, string? originalName)
    {
        chapter.FilePath = path;
        chapter.CurrentFile = originalName == null ? null : new CurrentFile
        {
            FileName = originalName,
            ReleaseTitle = "Spice and Wolf",
            VolumeMarker = chapter.VolumeMarker,
            ChapterMarker = string.Empty,
        };
    }

    /// <summary>
    /// Rejects JXL and prefers Oak, only the default has rules
    /// </summary>
    private async Task<Guid> AddProfile(bool isDefault, int minimumScore = 0, bool upgradesEnabled = false, int upgradeUntil = 0)
    {
        var profile = new ReleaseProfile
        {
            Name = "Test",
            IsDefault = isDefault,
            MinimumScore = minimumScore,
            UpgradesEnabled = upgradesEnabled,
            UpgradeUntilScore = upgradeUntil,
            Rules = !isDefault ? [] :
            [
                new ReleaseRule
                {
                    Name = "No JXL",
                    Action = RuleAction.Reject,
                    Conditions = [new RuleCondition { Field = RuleField.Name, Operator = RuleOperator.Contains, Values = ["JXL"] }],
                },
                new ReleaseRule
                {
                    Name = "Oak",
                    Score = 30,
                    Conditions = [new RuleCondition { Field = RuleField.Group, Operator = RuleOperator.AnyOf, Values = ["Oak"] }],
                },
            ],
        };
        _ctx.ReleaseProfiles.Add(profile);
        await _ctx.SaveChangesAsync();
        _ctx.ChangeTracker.Clear();

        return profile.Id;
    }

    private async Task CreateHandler()
    {
        var (unitOfWork, ctx, _) = await CreateDatabase();
        _ctx = ctx;
        _downloadService.StartDownload(Arg.Do<DownloadRequestDto>(_started.Add)).Returns(Task.CompletedTask);

        var parserService = new ParserService();
        _handler = new TorrentReleaseHandler(Substitute.For<ILogger<TorrentReleaseHandler>>(), unitOfWork, parserService, new ReleaseNameParser(),
            new TorrentReleaseInspector(_scannerService, parserService),
            new ReleaseDownloader(Substitute.For<ILogger<ReleaseDownloader>>(), unitOfWork, _downloadService,
                Substitute.For<IConnectionService>(), TestMetrics.Release()), TestMetrics.Release());
    }

    private Task<ReleaseHandlerResult> Handle(List<FeedRelease> releases, List<MonitoredSeriesSlimDto> series, AcquisitionOrigin origin = AcquisitionOrigin.Feed)
        => _handler.Handle(releases, series, origin, null, CancellationToken.None);

    private FeedRelease Torrent(string hash, string title, params string[] files)
    {
        var url = $"https://example.com/{hash}.torrent";
        _scannerService.ParseTorrentFile(url, Arg.Any<CancellationToken>())
            .Returns(new ParsedTorrentInfo("1MB", files.Select(f => new TorrentFile(f, f, 1)).ToList()));

        return new FeedRelease { Provider = Provider.Nyaa, ReleaseId = hash, ReleaseName = title, DownloadUrl = url };
    }

    private async Task<List<MonitoredSeriesSlimDto>> AddSeries(string title, params (string Volume, MonitoredChapterStatus Status)[] volumes)
    {
        var entity = new MonitoredSeries
        {
            Title = title,
            NormalizedTitle = title.ToNormalized(),
            Summary = string.Empty,
            BaseDir = string.Empty,
            Provider = Provider.Nyaa,
            HardcoverId = string.Empty,
            MangaBakaId = string.Empty,
            TitleOverride = string.Empty,
            ExternalId = string.Empty,
            SearchTitles = [],
            Chapters = [],
            Metadata = new MetadataBag(),
        };
        _ctx.MonitoredSeries.Add(entity);
        await _ctx.SaveChangesAsync();
        _ctx.ChangeTracker.Clear();

        return [new MonitoredSeriesSlimDto
        {
            Id = entity.Id,
            Title = title,
            BaseDir = string.Empty,
            Provider = Provider.Nyaa,
            HardcoverId = string.Empty,
            MangaBakaId = string.Empty,
            TitleOverride = string.Empty,
            ExternalId = string.Empty,
            SearchTitles = [new SearchTitle { Title = title, NormalizedTitle = title.ToNormalized() }],
            Chapters = volumes
                .Select(v => new MonitoredChapterSlimDto { ExternalId = v.Volume, VolumeMarker = v.Volume, ChapterMarker = string.Empty, Status = v.Status })
                .ToList(),
            Metadata = new MetadataBag(),
        }];
    }
}
