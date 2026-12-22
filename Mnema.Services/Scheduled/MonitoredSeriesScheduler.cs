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
using Mnema.API.Connections;
using Mnema.API.Content.Downloads;
using Mnema.API.Content.Parsing;
using Mnema.API.Content.Providers;
using Mnema.API.Content.Scanning;
using Mnema.API.Data;
using Mnema.API.Metrics;
using Mnema.API.Monitoring;
using Mnema.API.Scheduling;
using Mnema.API.Search;
using Mnema.Common.Extensions;
using Mnema.Models.DTOs.Content;
using Mnema.Models.Entities.Content;
using Mnema.Models.Enums;
using Mnema.Models.Publication;

namespace Mnema.Services.Scheduled;

internal sealed record ProcessResult(List<AcquiredRelease> Releases, int StartedDownloads, int FailedDownloads);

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
            await RunWatcher(scope, unitOfWork, searchService, entities, activity, cancellationToken);
        }
        catch (Exception ex)
        {
            activity.Failed(ex.Message);
            throw;
        }
    }

    private async Task RunWatcher(IServiceScope scope, IUnitOfWork unitOfWork, ISearchService searchService,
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

        var newReleases = await FilterProcessedReleases(unitOfWork, releases, cancellationToken);
        RecordFoundReleases(releases, newReleases);

        var result = await ProcessMonitoredReleases(scope, newReleases, entities, cancellationToken, activity);

        logger.LogInformation(
            "Found {TotalReleases} releases, {NewReleases} have not been processed. Started {StartedDownloads} downloads, {FailedDownloads} downloads failed. Ran for {Elapsed}",
            releases.Count,
            newReleases.Count,
            result.StartedDownloads,
            result.FailedDownloads,
            sw.Elapsed.ToReadableString()
        );

        var summary = $"{newReleases.Count} new releases, {result.StartedDownloads} matched";
        activity.Success(result.FailedDownloads > 0 ? $"{summary}, {result.FailedDownloads} failed to start" : summary);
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
        List<FeedRelease> releases, CancellationToken cancellationToken)
    {
        var releaseIds = releases.Select(r => r.ReleaseId).ToList();

        var newIds = await unitOfWork.AcquiredReleaseRepository
            .FilterReleases(releaseIds, cancellationToken);

        return releases.Where(r => newIds.Contains(r.ReleaseId)).ToList();
    }

    public async Task<ProcessResult> ProcessMonitoredReleases(
        IServiceScope scope, List<FeedRelease> releases,
        List<MonitoredSeriesSlimDto> monitoredReleases, CancellationToken cancellationToken,
        IActivity? activity = null
    )
    {
        var downloadService = scope.ServiceProvider.GetRequiredService<IDownloadService>();
        var connectionService = scope.ServiceProvider.GetRequiredService<IConnectionService>();
        var releaseUnitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        List<AcquiredRelease> acquiredReleases = [];
        HashSet<string> startedContent = [];

        var processedDownloads = 0;
        var failedDownloads = 0;

        var normalizedTitlesById = monitoredReleases.ToDictionary(
            m => m.Id,
            m => m.SearchTitles.Select(t => t.NormalizedTitle).ToList());

        var remainingSeries = new List<MonitoredSeriesSlimDto>(monitoredReleases);

        for (var i = 0; i < releases.Count; i++)
        {
            var release = releases[i];
            activity?.Update($"Processing release {i + 1} of {releases.Count}", ProcessStage, (float)i / releases.Count);

            var match = await FindMatch(scope, remainingSeries, release, normalizedTitlesById, cancellationToken);
            if (match == null) continue;

            var acquiredRelease = ToAcquiredRelease(release, match.Id);

            try
            {
                // Has to exist before the download starts, as the download will update it
                await releaseUnitOfWork.AcquiredReleaseRepository.AddRangeAsync([acquiredRelease], cancellationToken);
                await releaseUnitOfWork.CommitAsync(cancellationToken);

                if (string.IsNullOrEmpty(release.ContentId) || !startedContent.Contains(release.ContentId) || release.IsGroupedRelease)
                {

                    if (release.IsGroupedRelease || !await downloadService.HasContent(release.Provider, release.ContentId ?? release.ReleaseId))
                    {
                        var metadata = match.MetadataForDownloadRequest();
                        metadata.SetKey(RequestConstants.AllowPartialChapterData, true);
                        metadata.SetKey(RequestConstants.IsGroupedDownload, release.IsGroupedRelease);

                        await downloadService.StartDownload(new DownloadRequestDto
                        {
                            Provider = release.Provider,
                            Id = release.ContentId ?? release.ReleaseId,
                            BaseDir = match.BaseDir,
                            TempTitle = release.ContentName,
                            Metadata = metadata,
                            DownloadUrl = release.DownloadUrl,
                            StartImmediately = true,
                            AcquiredReleaseId = acquiredRelease.Id,
                        });
                        releaseMetrics.RecordDownload(release.Provider, ReleaseMetrics.DownloadStarted);
                    }
                    else
                    {
                        logger.LogDebug("Content {Title} - {Id} is already being downloaded, not starting new download",
                            release.ContentName.OrNonEmpty(match.Title), release.ContentId ?? release.ReleaseId);
                    }
                }
                else
                {
                    logger.LogDebug("Skipping release {@Release}", release);
                }

                if (!string.IsNullOrEmpty(release.ContentId))
                {
                    startedContent.Add(release.ContentId);
                }

                remainingSeries.Remove(match);
                acquiredReleases.Add(acquiredRelease);

                processedDownloads++;
            }
            catch (Exception e)
            {
                logger.LogError(e, "Error downloading content {Title} - {MonitoredSeriesId}", match.Title, match.Id);
                failedDownloads++;
                // Not in the history, so the next run tries again
                await releaseUnitOfWork.AcquiredReleaseRepository.Discard(acquiredRelease, CancellationToken.None);
                releaseMetrics.RecordDownload(release.Provider, ReleaseMetrics.DownloadFailed);

                connectionService.CommunicateException($"Error starting automatic download {match.Title} - {match.Id} - {match.Provider}", e);
            }

        }

        // This will include all releases, while only one per content is used.
        // This is correct as we don't want to start a new download for these. They'll have been downloaded already
        return new ProcessResult(acquiredReleases, processedDownloads, failedDownloads);
    }

    private static AcquiredRelease ToAcquiredRelease(FeedRelease release, Guid monitoredSeriesId) => new()
    {
        MonitoredSeriesId = monitoredSeriesId,
        Provider = release.Provider,
        ReleaseId = release.ReleaseId,
        ExternalId = release.ContentId.OrNonEmpty(release.ReleaseId),
        Title = release.ReleaseName.OrNonEmpty(release.ContentName),
        DownloadUrl = release.DownloadUrl,
        ReleaseDate = release.ReleaseDate == default ? null : release.ReleaseDate,
        Origin = AcquisitionOrigin.Feed,
        State = AcquisitionState.Pending,
    };

    public static async Task<MonitoredSeriesSlimDto?> FindMatch(
        IServiceScope scope, List<MonitoredSeriesSlimDto> monitoredReleases, FeedRelease release,
        IReadOnlyDictionary<Guid, List<string>> normalizedTitlesById, CancellationToken ct)
    {
        var parserService = scope.ServiceProvider.GetRequiredService<IParserService>();
        var scannerService = scope.ServiceProvider.GetRequiredService<IScannerService>();

        var toParseName = release.ContentName.OrNonEmpty(release.ReleaseName);

        var normalizedSeriesNamesByFormat = new Dictionary<ContentFormat, List<string>>();
        var chaptersByFormat = new Dictionary<ContentFormat, List<Chapter>>();

        ParsedTorrentInfo? torrent = null;

        foreach (var monitoredRelease in monitoredReleases.Where(m => m.Provider == release.Provider))
        {
            // Require exact match
            if (!string.IsNullOrEmpty(monitoredRelease.ExternalId))
            {
                if (monitoredRelease.ExternalId != release.ContentId)
                    continue;

                var chapter = monitoredRelease.Chapters
                    .FirstOrDefault(c => c.ExternalId == release.ReleaseId);

                if (chapter?.Status == MonitoredChapterStatus.NotMonitored)
                    return null;

                return monitoredRelease;
            }

            var normalizedTitles = normalizedTitlesById[monitoredRelease.Id];

            if (!normalizedSeriesNamesByFormat.TryGetValue(monitoredRelease.ContentFormat, out var normalizedSeriesNames))
            {
                normalizedSeriesNames = parserService.FullParse(toParseName, monitoredRelease.ContentFormat).Series
                    .Select(seriesName => seriesName.ToNormalized())
                    .ToList();
                normalizedSeriesNamesByFormat[monitoredRelease.ContentFormat] = normalizedSeriesNames;
            }

            var hasTitleMatch = normalizedSeriesNames.Any(normalizedTitles.Contains);

            if (!hasTitleMatch)
                continue;

            // Ensure the release is in the correct format
            torrent ??= await scannerService.ParseTorrentFile(release.DownloadUrl, ct);

            if (!chaptersByFormat.TryGetValue(monitoredRelease.ContentFormat, out var chapters))
            {
                chapters = torrent.Files
                    .Select(f =>
                    {
                        var chapterParseResult = parserService.FullParse(f.FileName, monitoredRelease.ContentFormat);

                        return new Chapter
                        {
                            Id = string.Empty,
                            Title = string.Empty,
                            FileName = f.FileName,
                            VolumeMarker = chapterParseResult.Volume.Value,
                            ChapterMarker = chapterParseResult.Chapter.Value,
                        };
                    }).ToList();
                chaptersByFormat[monitoredRelease.ContentFormat] = chapters;
            }

            var formats = chapters.Select(c => parserService.ParseFormat(c.FileName)).ToList();
            if (!formats.Contains(monitoredRelease.Format))
                continue;

            var shouldSkipDownload = chapters
                .Select(chapter => parserService.FindMatch(monitoredRelease.Chapters, chapter))
                .All(c => c?.Status is MonitoredChapterStatus.Available or MonitoredChapterStatus.NotMonitored);

            if (shouldSkipDownload)
                continue;

            return monitoredRelease;
        }

        return null;
    }
}
