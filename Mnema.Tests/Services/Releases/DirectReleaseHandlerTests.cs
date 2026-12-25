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

public class DirectReleaseHandlerTests(ITestOutputHelper testOutputHelper) : DatabaseTests(testOutputHelper)
{
    private readonly IDownloadService _downloadService = Substitute.For<IDownloadService>();
    private readonly IConnectionService _connectionService = Substitute.For<IConnectionService>();

    [Fact]
    public async Task ExternalIdMatch_StartsDownload()
    {
        var result = await Handle([CreateRelease("release-1", "123")], [CreateMonitoredSeries("123")]);

        await _downloadService.Received(1).StartDownload(Arg.Is<DownloadRequestDto>(d =>
            d.Provider == Provider.Mangadex && d.Id == "123"));
        Assert.Equal(new ReleaseHandlerResult(1, 0), result);
    }

    [Theory]
    [InlineData("456")]
    [InlineData("")]
    public async Task ExternalIdMismatch_IsSkipped(string externalId)
    {
        var result = await Handle([CreateRelease("release-1", "123")], [CreateMonitoredSeries(externalId)]);

        await _downloadService.DidNotReceiveWithAnyArgs().StartDownload(default!);
        Assert.Equal(new ReleaseHandlerResult(0, 0), result);
    }

    [Fact]
    public async Task ChapterNotMonitored_IsSkipped()
    {
        var series = CreateMonitoredSeries("123");
        series.Chapters = [new MonitoredChapterSlimDto { ExternalId = "release-1", Status = MonitoredChapterStatus.NotMonitored }];

        var result = await Handle([CreateRelease("release-1", "123")], [series]);

        await _downloadService.DidNotReceiveWithAnyArgs().StartDownload(default!);
        Assert.Equal(new ReleaseHandlerResult(0, 0), result);
    }

    [Fact]
    public async Task SameContentIdTwice_OnlyDownloadsOnce_ButCountsBoth()
    {
        // Two distinct monitored series that both resolve to the same underlying content id.
        var result = await Handle(
            [CreateRelease("r1", "abc"), CreateRelease("r2", "abc")],
            [CreateMonitoredSeries("abc"), CreateMonitoredSeries("abc")]);

        await _downloadService.Received(1).StartDownload(Arg.Any<DownloadRequestDto>());
        Assert.Equal(new ReleaseHandlerResult(2, 0), result);
    }

    [Fact]
    public async Task ContentAlreadyDownloading_IsNotStartedAgain_ButCounts()
    {
        _downloadService.HasContent(Provider.Mangadex, "123").Returns(true);

        var result = await Handle([CreateRelease("release-1", "123")], [CreateMonitoredSeries("123")]);

        await _downloadService.DidNotReceive().StartDownload(Arg.Any<DownloadRequestDto>());
        Assert.Equal(new ReleaseHandlerResult(1, 0), result);
    }

    [Fact]
    public async Task DownloadThrows_CountsFailedAndCommunicatesException()
    {
        _downloadService.StartDownload(Arg.Any<DownloadRequestDto>()).Returns(Task.FromException(new Exception("boom")));

        var result = await Handle([CreateRelease("release-1", "123")], [CreateMonitoredSeries("123")]);

        Assert.Equal(new ReleaseHandlerResult(0, 1), result);
        _connectionService.Received(1).CommunicateException(Arg.Any<string>(), Arg.Any<Exception>());
    }

    private async Task<ReleaseHandlerResult> Handle(List<FeedRelease> releases, List<MonitoredSeriesSlimDto> series)
    {
        var (unitOfWork, _, _) = await CreateDatabase();
        var downloader = new ReleaseDownloader(Substitute.For<ILogger<ReleaseDownloader>>(), unitOfWork,
            _downloadService, _connectionService, TestMetrics.Release());

        return await new DirectReleaseHandler(downloader).Handle(releases, series, AcquisitionOrigin.Feed, null, CancellationToken.None);
    }

    private static MonitoredSeriesSlimDto CreateMonitoredSeries(string externalId) => new()
    {
        Id = Guid.NewGuid(),
        Title = "Spice and Wolf",
        BaseDir = string.Empty,
        Provider = Provider.Mangadex,
        HardcoverId = string.Empty,
        MangaBakaId = string.Empty,
        TitleOverride = string.Empty,
        ExternalId = externalId,
        SearchTitles = [],
        Chapters = [],
        Metadata = new MetadataBag()
    };

    private static FeedRelease CreateRelease(string releaseId, string? contentId) => new()
    {
        Provider = Provider.Mangadex,
        ReleaseId = releaseId,
        ContentId = contentId,
    };
}
