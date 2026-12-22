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
            Torrent("c", "Spice and Wolf v01-02", "Spice and Wolf Vol. 1.cbz", "Spice and Wolf Vol. 2.cbz"),
        ], series);

        Assert.Equal(["a", "c"], _started.Select(d => d.Id));
        Assert.Equal(["Spice and Wolf Vol. 2.cbz"], _started[1].SourcePaths!);

        // Still downloading on the next run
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

    private async Task CreateHandler()
    {
        var (unitOfWork, ctx, _) = await CreateDatabase();
        _ctx = ctx;
        _downloadService.StartDownload(Arg.Do<DownloadRequestDto>(_started.Add)).Returns(Task.CompletedTask);

        var parserService = new ParserService();
        _handler = new TorrentReleaseHandler(Substitute.For<ILogger<TorrentReleaseHandler>>(), unitOfWork, parserService,
            new TorrentReleaseInspector(_scannerService, parserService),
            new ReleaseDownloader(Substitute.For<ILogger<ReleaseDownloader>>(), unitOfWork, _downloadService,
                Substitute.For<IConnectionService>(), TestMetrics.Release()));
    }

    private Task<ReleaseHandlerResult> Handle(List<FeedRelease> releases, List<MonitoredSeriesSlimDto> series)
        => _handler.Handle(releases, series, null, CancellationToken.None);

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
