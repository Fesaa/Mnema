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
using Mnema.API;
using Mnema.API.Content;
using Mnema.API.Metrics;
using Mnema.Common.Extensions;
using Mnema.Models.DTOs.Content;
using Mnema.Models.Entities.Content;
using Mnema.Models.Enums;
using Mnema.Models.Publication;
using Mnema.Services.ReleaseFiltering;

namespace Mnema.Services.Scheduled;

internal sealed record ProcessResult(List<ContentRelease> Releases, int StartedDownloads, int FailedDownloads);

internal class MonitoredSeriesScheduler(
    ILogger<MonitoredSeriesScheduler> logger,
    IServiceScopeFactory scopeFactory,
    IRecurringJobManagerV2 recurringJobManager,
    IWebHostEnvironment environment,
    IUnitOfWork unitOfWork,
    ReleaseMetrics releaseMetrics
) : IScheduled
{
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

        var entities = (await unitOfWork.MonitoredSeriesRepository.GetAll(MonitoredSeriesIncludes.Chapters, cancellationToken))
            .Where(ms => !ms.Metadata.GetKey(RequestConstants.DisableScheduledDownloading))
            .ToList();

        if (entities.Count == 0)
            return;

        var sw = Stopwatch.StartNew();

        var providers = await GetProviders(entities, cancellationToken);

        logger.LogDebug("Searching for recent updated for {ProviderCount} providers across {MonitoredSeries} monitored series",
            providers.Count, entities.Count);

        var releases = await searchService.SearchReleases(providers, cancellationToken);
        if (releases.Count == 0)
        {
            logger.LogDebug("No releases found across {Providers} providers", providers.Count);
            return;
        }

        var newReleases = await FilterProcessedReleases(unitOfWork, releases, cancellationToken);
        RecordFoundReleases(releases, newReleases);

        var result = await ProcessMonitoredReleases(scope, newReleases, entities, cancellationToken);
        unitOfWork.ContentReleaseRepository.AddRange(result.Releases);

        try
        {
            await unitOfWork.CommitAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "An error occurred while saving processed releases to the database. Duplicate downloads may start. Report this!");
        }

        logger.LogInformation(
            "Found {TotalReleases} releases, {NewReleases} have not been processed. Started {StartedDownloads} downloads, {FailedDownloads} downloads failed. Ran for {Elapsed}",
            releases.Count,
            newReleases.Count,
            result.StartedDownloads,
            result.FailedDownloads,
            sw.Elapsed.ToReadableString()
        );
    }

    protected async Task<List<Provider>> GetProviders(List<MonitoredSeries> entities, CancellationToken cancellationToken)
    {
        var providers = entities
            .Select(m => m.Provider)
            .Distinct()
            .ToList();

        var providerSettings = await unitOfWork.ProviderSettingsRepository.GetAllSettings(cancellationToken);
        var enabledProviders = providerSettings.Where(ps => ps.IsEnabled).Select(ps => ps.Provider).ToList();

        return providers.Where(enabledProviders.Contains).ToList();
    }

    private void RecordFoundReleases(List<ContentRelease> releases, List<ContentRelease> newReleases)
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

    private static async Task<List<ContentRelease>> FilterProcessedReleases(IUnitOfWork unitOfWork,
        List<ContentRelease> releases, CancellationToken cancellationToken)
    {
        var releaseIds = releases.Select(r => r.ReleaseId).ToList();

        var newIds = await unitOfWork.ContentReleaseRepository
            .FilterReleases(releaseIds, cancellationToken);

        return releases.Where(r => newIds.Contains(r.ReleaseId)).ToList();
    }

    public async Task<ProcessResult> ProcessMonitoredReleases(
        IServiceScope scope, List<ContentRelease> releases,
        List<MonitoredSeries> monitoredReleases, CancellationToken cancellationToken
    )
    {
        var downloadService = scope.ServiceProvider.GetRequiredService<IDownloadService>();
        var connectionService = scope.ServiceProvider.GetRequiredService<IConnectionService>();
        var filterEngine = scope.ServiceProvider.GetRequiredService<IReleaseFilterEngine>();
        var settingsService = scope.ServiceProvider.GetRequiredService<ISettingsService>();
        var decisionUnitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        var tieBreak = await settingsService.GetSettingAsync(ServerSettingKeys.ReleaseTieBreak, cancellationToken);

        HashSet<string> actedOnIds = [];
        HashSet<string> startedContent = [];
        var decisions = new List<ReleaseDecision>();

        var processedDownloads = 0;
        var failedDownloads = 0;

        var normalizedTitlesById = monitoredReleases.ToDictionary(
            m => m.Id,
            m => m.SearchTitles.Select(t => t.NormalizedTitle).ToList());

        var nowUtc = DateTime.UtcNow;
        var candidatesBySeries = new Dictionary<Guid, List<ReleaseCandidate<ContentRelease>>>();

        foreach (var release in releases)
        {
            var matches = await FindAllMatches(scope, monitoredReleases, release, normalizedTitlesById, cancellationToken);
            if (matches.Count == 0) continue;

            // Prefer a series that has no candidates yet (preserves one release per series),
            // otherwise let the releases compete on the first matching series
            var match = matches.FirstOrDefault(m => !candidatesBySeries.ContainsKey(m.Id)) ?? matches[0];

            var evaluation = await filterEngine.EvaluateAsync(BuildReleaseContext(release, nowUtc), cancellationToken);

            if (evaluation.Rejected)
            {
                logger.LogInformation("Release {ReleaseName} ({ReleaseId}) rejected by filter: {Reason}",
                    release.ReleaseName, release.ReleaseId, evaluation.Reason);

                decisions.Add(new ReleaseDecision
                {
                    Provider = release.Provider,
                    ReleaseId = release.ReleaseId,
                    Status = ReleaseDecisionStatus.Rejected,
                    Score = evaluation.Score,
                    Reason = evaluation.Reason ?? string.Empty,
                    RuleId = evaluation.RejectedByRuleId,
                });
                actedOnIds.Add(release.ReleaseId);
                continue;
            }

            if (!candidatesBySeries.TryGetValue(match.Id, out var candidates))
            {
                candidates = [];
                candidatesBySeries[match.Id] = candidates;
            }

            candidates.Add(new ReleaseCandidate<ContentRelease>(
                release, evaluation, release.ProviderInfo.GetKey(ReleaseInfoKeys.Seeders), release.ReleaseDate));
        }

        foreach (var (seriesId, candidates) in candidatesBySeries)
        {
            var match = monitoredReleases.First(m => m.Id == seriesId);
            var best = ReleaseFilterPipeline.SelectBest(candidates, tieBreak)!;

            foreach (var candidate in candidates.Where(c => !ReferenceEquals(c, best)))
            {
                decisions.Add(new ReleaseDecision
                {
                    Provider = candidate.Item.Provider,
                    ReleaseId = candidate.Item.ReleaseId,
                    Status = ReleaseDecisionStatus.Ignored,
                    Score = candidate.Evaluation.Score,
                    Reason = $"Not selected: another release for '{match.Title}' scored higher or won the tie-break ({tieBreak})",
                });
                actedOnIds.Add(candidate.Item.ReleaseId);
            }

            var release = best.Item;

            try
            {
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
                        });

                        decisions.Add(new ReleaseDecision
                        {
                            Provider = release.Provider,
                            ReleaseId = release.ReleaseId,
                            Status = ReleaseDecisionStatus.Selected,
                            Score = best.Evaluation.Score,
                            Reason = $"Selected for '{match.Title}' with score {best.Evaluation.Score}",
                        });
                        releaseMetrics.RecordDownload(release.Provider, ReleaseMetrics.DownloadStarted);
                    }
                    else
                    {
                        logger.LogDebug("Content {Title} - {Id} is already being downloaded, not starting new download",
                            release.ContentName.OrNonEmpty(match.Title), release.ContentId ?? release.ReleaseId);

                        decisions.Add(new ReleaseDecision
                        {
                            Provider = release.Provider,
                            ReleaseId = release.ReleaseId,
                            Status = ReleaseDecisionStatus.Ignored,
                            Score = best.Evaluation.Score,
                            Reason = "Content is already being downloaded or imported",
                        });
                    }
                }
                else
                {
                    logger.LogDebug("Skipping release {@Release}", release);

                    decisions.Add(new ReleaseDecision
                    {
                        Provider = release.Provider,
                        ReleaseId = release.ReleaseId,
                        Status = ReleaseDecisionStatus.Ignored,
                        Score = best.Evaluation.Score,
                        Reason = "Content was already started this run",
                    });
                }

                if (!string.IsNullOrEmpty(release.ContentId))
                {
                    startedContent.Add(release.ContentId);
                }

                actedOnIds.Add(release.ReleaseId);
                processedDownloads++;
            }
            catch (Exception e)
            {
                logger.LogError(e, "Error downloading content {Title} - {MonitoredSeriesId}", match.Title, match.Id);
                failedDownloads++;
                releaseMetrics.RecordDownload(release.Provider, ReleaseMetrics.DownloadFailed);

                connectionService.CommunicateException($"Error starting automatic download {match.Title} - {match.Id} - {match.Provider}", e);
            }

        }

        decisionUnitOfWork.ReleaseDecisionRepository.AddRange(decisions);

        // This will include all releases, while only one per content is used.
        // This is correct as we don't want to start a new download for these. They'll have been downloaded already
        return new ProcessResult(
            releases.Where(r => actedOnIds.Contains(r.ReleaseId)).ToList(),
            processedDownloads,
            failedDownloads
        );
    }

    private static ReleaseContext BuildReleaseContext(ContentRelease release, DateTime nowUtc)
    {
        var info = release.ProviderInfo;

        return new ReleaseContext
        {
            Provider = release.Provider,
            Title = release.ReleaseName.OrNonEmpty(release.ContentName),
            Description = info.GetKey(ReleaseInfoKeys.Description),
            Category = info.GetKey(ReleaseInfoKeys.Category),
            SizeBytes = long.TryParse(info.GetKey(ReleaseInfoKeys.SizeBytes), out var size) ? size : null,
            Seeders = info.GetKey(ReleaseInfoKeys.Seeders),
            Leechers = info.GetKey(ReleaseInfoKeys.Leechers),
            AgeHours = Math.Max(0, (nowUtc - release.ReleaseDate).TotalHours),
            ReleaseDateUtc = release.ReleaseDate,
        };
    }

    public static async Task<MonitoredSeries?> FindMatch(
        IServiceScope scope, List<MonitoredSeries> monitoredReleases, ContentRelease release,
        IReadOnlyDictionary<Guid, List<string>> normalizedTitlesById, CancellationToken ct)
    {
        var matches = await FindAllMatches(scope, monitoredReleases, release, normalizedTitlesById, ct);
        return matches.FirstOrDefault();
    }

    public static async Task<List<MonitoredSeries>> FindAllMatches(
        IServiceScope scope, List<MonitoredSeries> monitoredReleases, ContentRelease release,
        IReadOnlyDictionary<Guid, List<string>> normalizedTitlesById, CancellationToken ct)
    {
        var parserService = scope.ServiceProvider.GetRequiredService<IParserService>();
        var scannerService = scope.ServiceProvider.GetRequiredService<IScannerService>();

        var matches = new List<MonitoredSeries>();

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
                    return [];

                matches.Add(monitoredRelease);
                continue;
            }

            var normalizedTitles = normalizedTitlesById[monitoredRelease.Id];

            var toParseName = release.ContentName.OrNonEmpty(release.ReleaseName);
            var parseResult = parserService.FullParse(toParseName, monitoredRelease.ContentFormat);

            var hasTitleMatch = parseResult.Series.Any(seriesName =>
            {
                var normalizedSeriesName = seriesName.ToNormalized();

                return normalizedTitles.Any(title => title == normalizedSeriesName);
            });

            if (!hasTitleMatch)
                continue;

            // Ensure the release is in the correct format
            var chapters = (await scannerService.ParseTorrentFile(release.DownloadUrl, ct)).Files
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

            var formats = chapters.Select(c => parserService.ParseFormat(c.FileName)).ToList();
            if (!formats.Contains(monitoredRelease.Format))
                continue;

            var shouldSkipDownload = chapters
                .Select(chapter => parserService.FindMatch(monitoredRelease.Chapters, chapter))
                .All(c => c?.Status is MonitoredChapterStatus.Available or MonitoredChapterStatus.NotMonitored);

            if (shouldSkipDownload)
                continue;

            matches.Add(monitoredRelease);
        }

        return matches;
    }
}
