using System;
using System.IO.Abstractions;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Hangfire;
using Hangfire.Common;
using Hangfire.States;
using JetBrains.Annotations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Mnema.API.Activities;
using Mnema.API.Connections;
using Mnema.API.Content.Downloads;
using Mnema.API.Content.Parsing;
using Mnema.API.Content.Providers;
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
using Mnema.Services;
using NSubstitute;

namespace Mnema.Tests.Services;

[TestSubject(typeof(MonitoredSeriesService))]
public class MonitoredSeriesBuyTests
{
    private readonly IUnitOfWork _unitOfWork = Substitute.For<IUnitOfWork>();
    private readonly IDownloadService _downloadService = Substitute.For<IDownloadService>();
    private readonly IBackgroundJobClient _jobs = Substitute.For<IBackgroundJobClient>();
    private readonly IRepository _repository = Substitute.For<IRepository, IChapterStore>();

    private readonly MonitoredSeries _series = new()
    {
        Id = Guid.NewGuid(), Title = "Series", BaseDir = "Series", Provider = Provider.TappyToon, ExternalId = "1529", Metadata = [],
    };
    private readonly MonitoredChapter _chapter = new()
    {
        Id = Guid.NewGuid(), ExternalId = "5", Title = "Episode 5", Status = MonitoredChapterStatus.Locked, Price = 400,
    };

    [Theory]
    [InlineData(ChapterPurchaseState.Bought)]
    [InlineData(ChapterPurchaseState.AlreadyUnlocked)]
    public async Task BuyChapter_UsesTheConfirmedPrice_AndDownloads(ChapterPurchaseState state)
    {
        StoreReturns(state);

        await CreateService().BuyChapter(_series.Id, _chapter.Id, 350);

        await ((IChapterStore)_repository).Received(1).BuyChapter(
            Arg.Is<ScheduledSeries>(s => s.Id == _series.Id && s.ExternalId == "1529"), "5", 350, Arg.Any<CancellationToken>());
        Assert.Equal(MonitoredChapterStatus.Missing, _chapter.Status);
        Assert.Null(_chapter.Price);
        Assert.Equal(nameof(IMonitoredSeriesService.DownloadBoughtChapter), QueuedJob().Job.Method.Name);
    }

    [Fact]
    public async Task BuyChapter_Refused_StaysLockedAndRefreshes()
    {
        StoreReturns(ChapterPurchaseState.NotBought, "The price has changed");

        var ex = await Assert.ThrowsAsync<BadRequestException>(() => CreateService().BuyChapter(_series.Id, _chapter.Id, 400));

        Assert.Equal("The price has changed", ex.Message);
        Assert.Equal(MonitoredChapterStatus.Locked, _chapter.Status);
        Assert.Equal(nameof(IMonitoredSeriesService.RefreshMetadata), QueuedJob().Job.Method.Name);
    }

    [Theory]
    [InlineData(MonitoredChapterStatus.Missing)]
    [InlineData(MonitoredChapterStatus.Available)]
    [InlineData(MonitoredChapterStatus.NotMonitored)]
    public async Task BuyChapter_NotLocked_BuysNothing(MonitoredChapterStatus status)
    {
        _chapter.Status = status;

        await Assert.ThrowsAsync<BadRequestException>(() => CreateService().BuyChapter(_series.Id, _chapter.Id, 400));

        await ((IChapterStore)_repository).DidNotReceiveWithAnyArgs().BuyChapter(default!, default!, default, default);
    }

    [Fact]
    public async Task DownloadBoughtChapter_WaitsForTheCurrentDownload()
    {
        _chapter.Status = MonitoredChapterStatus.Missing;
        _downloadService.HasContent(Provider.TappyToon, "1529").Returns(true, false);
        var service = CreateService();

        await service.DownloadBoughtChapter(_series.Id, _chapter.Id);

        await _downloadService.DidNotReceiveWithAnyArgs().StartDownload(default!);
        var (job, state) = QueuedJob();
        Assert.Equal(nameof(IMonitoredSeriesService.DownloadBoughtChapter), job.Method.Name);
        Assert.IsType<ScheduledState>(state);

        await service.DownloadBoughtChapter(_series.Id, _chapter.Id);

        await _downloadService.Received(1).StartDownload(Arg.Is<DownloadRequestDto>(r => r.Id == "1529" && r.StartImmediately));
    }

    [Fact]
    public async Task DownloadBoughtChapter_AlreadyAvailable_StopsWaiting()
    {
        _chapter.Status = MonitoredChapterStatus.Available;
        _downloadService.HasContent(Provider.TappyToon, "1529").Returns(true);

        await CreateService().DownloadBoughtChapter(_series.Id, _chapter.Id);

        Assert.Empty(_jobs.ReceivedCalls());
        await _downloadService.DidNotReceiveWithAnyArgs().StartDownload(default!);
    }

    private void StoreReturns(ChapterPurchaseState state, string? reason = null)
    {
        ((IChapterStore)_repository).BuyChapter(default!, default!, default, default).ReturnsForAnyArgs(new ChapterPurchase
        {
            MonitoredSeriesId = _series.Id, SeriesTitle = "Series", Provider = Provider.TappyToon, ExternalId = "1529", ChapterId = "5",
            Title = "Episode 5", Language = "en", Order = 4, State = state, FailureReason = reason,
        });
    }

    private (Job Job, IState State) QueuedJob()
    {
        var arguments = Assert.Single(_jobs.ReceivedCalls()).GetArguments();
        return ((Job)arguments[0]!, (IState)arguments[1]!);
    }

    private MonitoredSeriesService CreateService()
    {
        _unitOfWork.MonitoredSeriesRepository.GetById(_series.Id, Arg.Any<MonitoredSeriesIncludes>(), Arg.Any<CancellationToken>()).Returns(_series);
        _unitOfWork.MonitoredSeriesRepository.GetChapter(_series.Id, _chapter.Id, Arg.Any<CancellationToken>()).Returns(_chapter);

        return new MonitoredSeriesService(
            Substitute.For<ILogger<MonitoredSeriesService>>(),
            Substitute.For<IScannerService>(),
            new ParserService(),
            _downloadService,
            Substitute.For<IMetadataResolver>(),
            new ApplicationConfiguration { BaseDir = "/base" },
            _unitOfWork,
            new ServiceCollection().AddKeyedSingleton(Provider.TappyToon, _repository).BuildServiceProvider(),
            Substitute.For<IMessageService>(),
            Substitute.For<IConnectionService>(),
            Substitute.For<IMetadataService>(),
            Substitute.For<INamingService>(),
            Substitute.For<IChapterCombineService>(),
            new FileSystem(),
            Substitute.For<IKavitaApiClientFactory>(),
            Substitute.For<IActivityService>(),
            _jobs);
    }
}
