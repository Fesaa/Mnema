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
using Mnema.Common;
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
    public async Task DownloadMissing(Guid seriesId, MetadataBag metadata, CancellationToken cancellationToken)
    {
        var title = (await unitOfWork.MonitoredSeriesRepository.GetSlimById(seriesId, cancellationToken))?.Title
            ?? throw new NotFoundException();

        await using var activity = activityService.Start(ActivityCategory.Search, "Searching for missing releases",
            $"{title}: Waiting for other searches to finish", WatcherStages);

        try
        {
            using var _ = await ReleaseLock.LockAsync(cancellationToken);
            using var scope = scopeFactory.CreateScope();

            var sw = Stopwatch.StartNew();

            var scopedUnitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
            var searchService = scope.ServiceProvider.GetRequiredService<ISearchService>();

            var series = await scopedUnitOfWork.MonitoredSeriesRepository.GetSlimById(seriesId, cancellationToken)
                ?? throw new NotFoundException();

            if ((await GetProviders([series], cancellationToken)).Count == 0)
            {
                activity.Failed($"{series.Title}: {series.Provider} is disabled");
                return;
            }

            // Without known chapters, everything that isn't on disk is missing
            if (series.Chapters.Count > 0 && !series.Chapters.Any(c => c.Status is MonitoredChapterStatus.Missing or MonitoredChapterStatus.Upcoming))
            {
                activity.Success($"{series.Title}: Nothing is missing");
                return;
            }

            var releases = await searchService.SearchReleasesForSeries(series, metadata,
                (searchTitle, progress) => activity.Update($"{series.Title}: Searching for {searchTitle}", SearchStage, progress),
                cancellationToken);
            var usable = await FilterProcessedReleases(scopedUnitOfWork, releases, true, cancellationToken);
            RecordFoundReleases(releases, usable);

            var result = await HandleReleases(usable, [series], AcquisitionOrigin.Search, activity, cancellationToken);

            logger.LogInformation(
                "Found {TotalReleases} releases for {Title}, {UsableReleases} can be used. Started {StartedDownloads} downloads, {FailedDownloads} downloads failed. Ran for {Elapsed}",
                releases.Count,
                series.Title,
                usable.Count,
                result.Started,
                result.Failed,
                sw.Elapsed.ToReadableString()
            );

            var summary = $"{series.Title}: {releases.Count} releases found, {result.Started} downloads started";
            activity.Success(result.Failed > 0 ? $"{summary}, {result.Failed} failed" : summary);
        }
        catch (Exception ex)
        {
            activity.Failed($"{title}: {ex.Message}");
            throw;
        }
    }

    private async Task RunWatcher(IUnitOfWork unitOfWork, ISearchService searchService,
        List<MonitoredSeriesSlimDto> entities, IActivity activity, CancellationToken cancellationToken)
    {
        var sw = Stopwatch.StartNew();

        var providers = await GetProviders(entities, cancellationToken);

        logger.LogTrace("Searching for recent updated for {ProviderCount} providers across {MonitoredSeries} monitored series",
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

        var result = await HandleReleases(newReleases, entities, AcquisitionOrigin.Feed, activity, cancellationToken);

        // Runs every 15 minutes, and most of the time there is nothing to do
        var logLevel = result.Started > 0 || result.Failed > 0 ? LogLevel.Information : LogLevel.Debug;
        logger.Log(logLevel,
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
        AcquisitionOrigin origin, IActivity activity, CancellationToken cancellationToken)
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
                    origin,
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
