using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Hangfire;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Mnema.API.Activities;
using Mnema.API.Content.Releases;
using Mnema.API.Data;
using Mnema.API.Metrics;
using Mnema.API.Monitoring;
using Mnema.API.Scheduling;
using Mnema.API.Search;
using Mnema.Common.Exceptions;
using Mnema.Common.Extensions;
using Mnema.Models.DTOs.Content;
using Mnema.Models.Entities.Content;
using Mnema.Models.Enums;

namespace Mnema.Services.Scheduled;

internal class MonitoredSeriesScheduler(
    ILogger<MonitoredSeriesScheduler> logger,
    IServiceScopeFactory scopeFactory,
    IRecurringJobManagerV2 recurringJobManager,
    IWebHostEnvironment environment,
    IUnitOfWork unitOfWork,
    ReleaseMetrics releaseMetrics,
    IActivityService activityService
) : IScheduled
{
    private const int SearchStage = 1;
    private const int ProcessStage = 2;

    private static readonly ActivityStages WatcherStages = ActivityStages.Weighted(80, 20);

    // Load the series after acquiring it, the previous run may have changed what is missing
    private static readonly SemaphoreSlim ReleaseLock = new(1, 1);

    private const string WatcherJobId = "monitored-releases.rss";
    private const string WatcherDescription = "monitored releases watcher";
    private const string CronExpression = "*/15 * * * *";

    private readonly RecurringJobOptions _recurringJobOptions = new()
    {
        TimeZone = TimeZoneInfo.Local
    };

    public Task EnsureScheduledAsync(CancellationToken cancellationToken)
    {
        if (environment.IsDevelopment())
        {
            logger.LogDebug("Updating {WatcherDescription} in development as a monthly recurring job", WatcherDescription);
            recurringJobManager.AddOrUpdate<MonitoredSeriesScheduler>(WatcherJobId,
                j => j.RunWatcher(CancellationToken.None),
                "0 0 1 * *", _recurringJobOptions);
        }
        else
        {
            logger.LogDebug("Registering {WatcherDescription} task with cron {cron}", WatcherDescription, CronExpression);
            recurringJobManager.AddOrUpdate<MonitoredSeriesScheduler>(WatcherJobId,
                j => j.RunWatcher(CancellationToken.None),
                CronExpression, _recurringJobOptions);
        }

        return Task.CompletedTask;
    }

    public async Task RunWatcher(CancellationToken cancellationToken)
    {
        using var _ = await ReleaseLock.LockAsync(cancellationToken);
        using var scope = scopeFactory.CreateScope();

        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var searchService = scope.ServiceProvider.GetRequiredService<ISearchService>();

        var entities = (await unitOfWork.MonitoredSeriesRepository.GetAllSlimUntrackedAsync(cancellationToken))
            .Where(ms => !ms.Metadata.GetKey(RequestConstants.DisableScheduledDownloading))
            .ToList();

        if (entities.Count == 0)
            return;

        await using var activity = activityService.Start(ActivityCategory.Releases, "Checking for new releases", stages: WatcherStages);

        try
        {
            await RunWatcher(unitOfWork, searchService, entities, activity, cancellationToken);
        }
        catch (Exception ex)
        {
            activity.Failed(ex.Message);
            throw;
        }
    }

    [AutomaticRetry(Attempts = 0)]
    public async Task DownloadMissing(Guid seriesId, CancellationToken cancellationToken)
    {
        using var _ = await ReleaseLock.LockAsync(cancellationToken);
        using var scope = scopeFactory.CreateScope();

        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var searchService = scope.ServiceProvider.GetRequiredService<ISearchService>();

        var series = await unitOfWork.MonitoredSeriesRepository.GetSlimById(seriesId, cancellationToken)
            ?? throw new NotFoundException();

        await using var activity = activityService.Start(ActivityCategory.Search, "Searching for missing releases", series.Title, WatcherStages);

        try
        {
            if ((await GetProviders([series], cancellationToken)).Count == 0)
            {
                activity.Failed($"{series.Title}: {series.Provider} is disabled");
                return;
            }

            if (series.Chapters.Count == 0)
            {
                activity.Failed($"{series.Title}: No volumes or chapters are known, link it to metadata first");
                return;
            }

            if (!series.Chapters.Any(c => c.Status is MonitoredChapterStatus.Missing or MonitoredChapterStatus.Upcoming))
            {
                activity.Success($"{series.Title}: Nothing is missing");
                return;
            }

            var releases = await searchService.SearchReleasesForSeries(series, cancellationToken);
            var usable = await FilterProcessedReleases(unitOfWork, releases, true, cancellationToken);
            var result = await HandleReleases(usable, [series], true, activity, cancellationToken);

            var summary = $"{series.Title}: {releases.Count} releases found, {result.Started} downloads started";
            activity.Success(result.Failed > 0 ? $"{summary}, {result.Failed} failed" : summary);
        }
        catch (Exception ex)
        {
            activity.Failed($"{series.Title}: {ex.Message}");
            throw;
        }
    }

    private async Task RunWatcher(IUnitOfWork unitOfWork, ISearchService searchService,
        List<MonitoredSeriesSlimDto> entities, IActivity activity, CancellationToken cancellationToken)
    {
        var sw = Stopwatch.StartNew();

        var providers = await GetProviders(entities, cancellationToken);

        logger.LogDebug("Searching for recent updated for {ProviderCount} providers across {MonitoredSeries} monitored series",
            providers.Count, entities.Count);

        List<FeedRelease> releases = [];
        for (var i = 0; i < providers.Count; i++)
        {
            activity.Update($"Searching {providers[i]}", SearchStage, (float)i / providers.Count);
            releases.AddRange(await searchService.SearchReleases([providers[i]], cancellationToken));
        }

        if (releases.Count == 0)
        {
            logger.LogDebug("No releases found across {Providers} providers", providers.Count);
            activity.Success("No releases found");
            return;
        }

        var newReleases = await FilterProcessedReleases(unitOfWork, releases, false, cancellationToken);
        RecordFoundReleases(releases, newReleases);

        var result = await HandleReleases(newReleases, entities, false, activity, cancellationToken);

        logger.LogInformation(
            "Found {TotalReleases} releases, {NewReleases} have not been processed. Started {StartedDownloads} downloads, {FailedDownloads} downloads failed. Ran for {Elapsed}",
            releases.Count,
            newReleases.Count,
            result.Started,
            result.Failed,
            sw.Elapsed.ToReadableString()
        );

        var summary = $"{newReleases.Count} new releases, {result.Started} matched";
        activity.Success(result.Failed > 0 ? $"{summary}, {result.Failed} failed to start" : summary);
    }

    protected async Task<List<Provider>> GetProviders(List<MonitoredSeriesSlimDto> entities, CancellationToken cancellationToken)
    {
        var providers = entities
            .Select(m => m.Provider)
            .Distinct()
            .ToList();

        var providerSettings = await unitOfWork.ProviderSettingsRepository.GetAllSettings(cancellationToken);
        var enabledProviders = providerSettings.Where(ps => ps.IsEnabled).Select(ps => ps.Provider).ToList();

        return providers.Where(enabledProviders.Contains).ToList();
    }

    private void RecordFoundReleases(List<FeedRelease> releases, List<FeedRelease> newReleases)
    {
        foreach (var group in newReleases.GroupBy(r => r.Provider))
        {
            releaseMetrics.RecordFound(group.Key, ReleaseMetrics.ResultNew, group.Count());
        }

        foreach (var group in releases.Except(newReleases).GroupBy(r => r.Provider))
        {
            releaseMetrics.RecordFound(group.Key, ReleaseMetrics.ResultKnown, group.Count());
        }
    }

    private static async Task<List<FeedRelease>> FilterProcessedReleases(IUnitOfWork unitOfWork,
        List<FeedRelease> releases, bool allowImported, CancellationToken cancellationToken)
    {
        var releaseIds = releases.Select(r => r.ReleaseId).ToList();

        var newIds = await unitOfWork.AcquiredReleaseRepository
            .FilterReleases(releaseIds, allowImported, cancellationToken);

        // Grouped releases are tracked per series, which are only known after opening them
        return releases.Where(r => r.IsGroupedRelease || newIds.Contains(r.ReleaseId)).ToList();
    }

    private async Task<ReleaseHandlerResult> HandleReleases(List<FeedRelease> releases, List<MonitoredSeriesSlimDto> monitoredSeries,
        bool automaticSearch, IActivity activity, CancellationToken cancellationToken)
    {
        var started = 0;
        var failed = 0;
        var handled = 0;

        foreach (var group in releases.GroupBy(r => r.Provider))
        {
            var providerReleases = group.ToList();
            var offset = handled;

            try
            {
                using var scope = scopeFactory.CreateScope();
                var handler = scope.ServiceProvider.GetRequiredKeyedService<IReleaseHandler>(group.Key);

                var result = await handler.Handle(
                    providerReleases,
                    monitoredSeries.Where(m => m.Provider == group.Key).ToList(),
                    automaticSearch,
                    i => activity.Update($"Processing release {offset + i + 1} of {releases.Count}", ProcessStage, (float)(offset + i) / releases.Count),
                    cancellationToken);

                started += result.Started;
                failed += result.Failed;
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                logger.LogError(ex, "Failed to handle releases from {Provider}", group.Key.ToString());
                failed++;
            }

            handled += providerReleases.Count;
        }

        return new ReleaseHandlerResult(started, failed);
    }
}
