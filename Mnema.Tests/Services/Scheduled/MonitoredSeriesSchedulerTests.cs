using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Hangfire;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Mnema.API.Activities;
using Mnema.API.Connections;
using Mnema.API.Content.Downloads;
using Mnema.API.Content.Parsing;
using Mnema.API.Content.Releases;
using Mnema.API.Content.Scanning;
using Mnema.API.Data;
using Mnema.API.Search;
using Mnema.Common;
using Mnema.Common.Extensions;
using Mnema.Models.DTOs.Content;
using Mnema.Models.Entities;
using Mnema.Models.Entities.Content;
using Mnema.Models.Enums;
using Mnema.Services.Releases;
using Mnema.Services.Scheduled;
using Mnema.Tests.Common;
using NSubstitute;
using Xunit.Abstractions;

namespace Mnema.Tests.Services.Scheduled;

public class MonitoredSeriesSchedulerTest(ITestOutputHelper testOutputHelper) : DatabaseTests(testOutputHelper)
{
    #region RunWatcher

    [Fact]
    public async Task RunWatcher_NoMonitoredSeries_DoesNotSearch()
    {
        var (unitOfWork, _, _) = await CreateDatabase();
        var scheduler = CreateScheduler(unitOfWork, out var scopeFactory);

        var searchService = Substitute.For<ISearchService>();
        var scope = CreateScope(Substitute.For<IParserService>(), Substitute.For<IScannerService>(),
            Substitute.For<IDownloadService>(), Substitute.For<IConnectionService>(), unitOfWork, searchService);
        scopeFactory.CreateScope().Returns(scope);

        await scheduler.RunWatcher(CancellationToken.None);

        await searchService.DidNotReceiveWithAnyArgs().SearchReleases(default!, default);
    }

    [Fact]
    public async Task RunWatcher_NoReleasesFound_DoesNotPersistAnything()
    {
        var (unitOfWork, ctx, _) = await CreateDatabase();
        var scheduler = CreateScheduler(unitOfWork, out var scopeFactory);

        ctx.MonitoredSeries.Add(CreateMonitoredSeriesEntity(externalId: "123"));
        ctx.ProviderSettings.Add(new ProviderSettings { Provider = Provider.Nyaa });
        await ctx.SaveChangesAsync();
        ctx.ChangeTracker.Clear();

        var searchService = Substitute.For<ISearchService>();
        searchService.SearchReleases(Arg.Any<List<Provider>>(), Arg.Any<CancellationToken>()).Returns([]);

        var scope = CreateScope(Substitute.For<IParserService>(), Substitute.For<IScannerService>(),
            Substitute.For<IDownloadService>(), Substitute.For<IConnectionService>(), unitOfWork, searchService);
        scopeFactory.CreateScope().Returns(scope);

        await scheduler.RunWatcher(CancellationToken.None);

        Assert.Empty(await ctx.AcquiredReleases.ToListAsync());
    }

    [Fact]
    public async Task RunWatcher_ReleaseAlreadyProcessed_IsFilteredOut()
    {
        var (unitOfWork, ctx, _) = await CreateDatabase();
        var scheduler = CreateScheduler(unitOfWork, out var scopeFactory);

        ctx.MonitoredSeries.Add(CreateMonitoredSeriesEntity(externalId: "123"));
        ctx.AcquiredReleases.Add(new AcquiredRelease
        {
            Provider = Provider.Nyaa,
            ReleaseId = "r1",
            ExternalId = "123",
            Title = string.Empty,
            Origin = AcquisitionOrigin.Feed,
            State = AcquisitionState.Imported,
        });
        ctx.ProviderSettings.Add(new ProviderSettings { Provider = Provider.Nyaa });
        await ctx.SaveChangesAsync();
        ctx.ChangeTracker.Clear();

        var searchService = Substitute.For<ISearchService>();
        searchService.SearchReleases(Arg.Any<List<Provider>>(), Arg.Any<CancellationToken>())
            .Returns([CreateRelease(releaseId: "r1", contentId: "123")]);

        var downloadService = Substitute.For<IDownloadService>();
        var scope = CreateScope(Substitute.For<IParserService>(), Substitute.For<IScannerService>(),
            downloadService, Substitute.For<IConnectionService>(), unitOfWork, searchService);
        scopeFactory.CreateScope().Returns(scope);

        await scheduler.RunWatcher(CancellationToken.None);

        await downloadService.DidNotReceiveWithAnyArgs().StartDownload(default!);
        Assert.Single(await ctx.AcquiredReleases.ToListAsync());
    }

    [Fact]
    public async Task RunWatcher_NewRelease_StartsDownloadAndPersistsRelease()
    {
        var (unitOfWork, ctx, _) = await CreateDatabase();
        var scheduler = CreateScheduler(unitOfWork, out var scopeFactory);

        var series = CreateMonitoredSeriesEntity(externalId: "123");
        ctx.MonitoredSeries.Add(series);
        ctx.ProviderSettings.Add(new ProviderSettings { Provider = Provider.Nyaa });
        await ctx.SaveChangesAsync();
        ctx.ChangeTracker.Clear();

        var release = CreateRelease(releaseId: "r-new", contentId: "123");

        var searchService = Substitute.For<ISearchService>();
        searchService.SearchReleases(Arg.Any<List<Provider>>(), Arg.Any<CancellationToken>()).Returns([release]);

        var downloadService = Substitute.For<IDownloadService>();
        var scope = CreateScope(Substitute.For<IParserService>(), Substitute.For<IScannerService>(),
            downloadService, Substitute.For<IConnectionService>(), unitOfWork, searchService);
        scopeFactory.CreateScope().Returns(scope);

        await scheduler.RunWatcher(CancellationToken.None);

        await downloadService.Received(1).StartDownload(Arg.Any<DownloadRequestDto>());

        var saved = await ctx.AcquiredReleases.ToListAsync();
        Assert.Single(saved);
        Assert.Equal("r-new", saved[0].ReleaseId);
        Assert.Equal("123", saved[0].ExternalId);
        Assert.Equal(series.Id, saved[0].MonitoredSeriesId);
        Assert.Equal(AcquisitionOrigin.Feed, saved[0].Origin);
        Assert.Equal(AcquisitionState.Pending, saved[0].State);
    }

    [Fact]
    public async Task RunWatcher_SeriesDeletedDuringRun_StillPersistsRelease()
    {
        var (unitOfWork, ctx, _) = await CreateDatabase();
        var scheduler = CreateScheduler(unitOfWork, out var scopeFactory);

        ctx.MonitoredSeries.Add(CreateMonitoredSeriesEntity(externalId: "123"));
        ctx.ProviderSettings.Add(new ProviderSettings { Provider = Provider.Nyaa });
        await ctx.SaveChangesAsync();
        ctx.ChangeTracker.Clear();

        var searchService = Substitute.For<ISearchService>();
        searchService.SearchReleases(Arg.Any<List<Provider>>(), Arg.Any<CancellationToken>())
            .Returns([CreateRelease(releaseId: "r-new", contentId: "123")]);

        var downloadService = Substitute.For<IDownloadService>();
        downloadService.StartDownload(Arg.Any<DownloadRequestDto>())
            .Returns(_ => ctx.MonitoredSeries.ExecuteDeleteAsync());
        var scope = CreateScope(Substitute.For<IParserService>(), Substitute.For<IScannerService>(),
            downloadService, Substitute.For<IConnectionService>(), unitOfWork, searchService);
        scopeFactory.CreateScope().Returns(scope);

        await scheduler.RunWatcher(CancellationToken.None);

        ctx.ChangeTracker.Clear();
        var saved = Assert.Single(await ctx.AcquiredReleases.ToListAsync());
        Assert.Null(saved.MonitoredSeriesId);
    }

    #endregion

    #region Helpers

    private static MonitoredSeries CreateMonitoredSeriesEntity(string externalId = "", Provider provider = Provider.Nyaa) => new()
    {
        Id = Guid.NewGuid(),
        Title = "Spice and Wolf",
        NormalizedTitle = "Spice and Wolf".ToNormalized(),
        Summary = string.Empty,
        BaseDir = string.Empty,
        Provider = provider,
        HardcoverId = string.Empty,
        MangaBakaId = string.Empty,
        TitleOverride = string.Empty,
        ExternalId = externalId,
        SearchTitles = [],
        Chapters = [],
        Metadata = new MetadataBag()
    };

    private static FeedRelease CreateRelease(string releaseId, string? contentId, Provider provider = Provider.Nyaa) => new()
    {
        Provider = provider,
        ReleaseId = releaseId,
        ContentId = contentId,
    };

    private MonitoredSeriesScheduler CreateScheduler(IUnitOfWork unitOfWork, out IServiceScopeFactory scopeFactory)
    {
        scopeFactory = Substitute.For<IServiceScopeFactory>();

        return new MonitoredSeriesScheduler(
            Substitute.For<ILogger<MonitoredSeriesScheduler>>(),
            scopeFactory,
            Substitute.For<IRecurringJobManagerV2>(),
            Substitute.For<IWebHostEnvironment>(),
            unitOfWork,
            TestMetrics.Release(),
            Substitute.For<IActivityService>());
    }

    private static IServiceScope CreateScope(
        IParserService parser,
        IScannerService scanner,
        IDownloadService? downloadService = null,
        IConnectionService? connectionService = null,
        IUnitOfWork? unitOfWork = null,
        ISearchService? searchService = null)
    {
        var provider = Substitute.For<IServiceProvider, IKeyedServiceProvider>();
        provider.GetService(typeof(IParserService)).Returns(parser);
        provider.GetService(typeof(IScannerService)).Returns(scanner);

        if (downloadService != null)
            provider.GetService(typeof(IDownloadService)).Returns(downloadService);

        if (connectionService != null)
            provider.GetService(typeof(IConnectionService)).Returns(connectionService);

        if (unitOfWork != null)
            provider.GetService(typeof(IUnitOfWork)).Returns(unitOfWork);

        if (searchService != null)
            provider.GetService(typeof(ISearchService)).Returns(searchService);

        if (unitOfWork != null && downloadService != null && connectionService != null)
        {
            var downloader = new ReleaseDownloader(Substitute.For<ILogger<ReleaseDownloader>>(), unitOfWork,
                downloadService, connectionService, TestMetrics.Release());
            ((IKeyedServiceProvider)provider).GetRequiredKeyedService(typeof(IReleaseHandler), Arg.Any<object?>())
                .Returns(new DirectReleaseHandler(downloader));
        }

        var scope = Substitute.For<IServiceScope>();
        scope.ServiceProvider.Returns(provider);

        return scope;
    }

    #endregion
}
