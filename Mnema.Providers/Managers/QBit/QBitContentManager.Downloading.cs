using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Hangfire;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Mnema.API.Connections;
using Mnema.API.Content.Parsing;
using Mnema.API.Content.Providers;
using Mnema.API.Content.Scanning;
using Mnema.API.Data;
using Mnema.API.Localization;
using Mnema.API.Metadata;
using Mnema.API.Monitoring;
using Mnema.API.Notifications;
using Mnema.API.Scheduling;
using Mnema.API.Settings;
using Mnema.Common.Exceptions;
using Mnema.Common.Extensions;
using Mnema.Models.DTOs.Content;
using Mnema.Models.Entities.Content;
using Mnema.Models.Publication;
using BuildInfo = Mnema.Common.BuildInfo;
using Mnema.Common.Helpers;
using Mnema.Integrations.QBittorrent;
using Mnema.Providers.Extensions;

namespace Mnema.Providers.Managers.QBit;

internal partial class QBitContentManager
{
    /// <summary>
    /// Max amount of retries, to allow qBit to load the .torrent
    /// </summary>
    private const int NewTorrentAttempts = 30;

    internal TimeSpan TorrentPollInterval { get; init; } = TimeSpan.FromSeconds(2);

    [Queue(HangfireQueue.TorrentDownload)]
    [DisableConcurrentExecution(timeoutInSeconds: 86400 * 2)]
    [AutomaticRetry(Attempts = 1, OnAttemptsExceeded = AttemptsExceededAction.Delete)]
    public async Task DownloadTorrent(DownloadRequestDto request, CancellationToken ct)
    {
        try
        {
            await StartTorrent(request, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            await acquisitionTracker.Failed(ToTarget(request), ex.Message);
            throw;
        }
    }

    private async Task StartTorrent(DownloadRequestDto request, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(request.DownloadUrl))
            return;

        using var scope = scopeFactory.CreateScope();
        var services = ResolveServices(scope.ServiceProvider);

        var series = await services.MetadataResolver.ResolveSeriesAsync(request.Provider, request.Metadata, ct);
        var title = ResolveTitle(request, series, services.ParserService);

        if (string.IsNullOrEmpty(title))
        {
            logger.LogWarning("[{Id}] Downloaded content has no title, aborting download", request.Id);
            await acquisitionTracker.Failed(ToTarget(request), "Could not find a title for this release");
            return;
        }

        if (await HasDuplicateDownloadAsync(services.UnitOfWork, request, ct))
        {
            logger.LogDebug("[{Title}/{Id}] A download for this content is already queued, skipping", title, request.Id);
            return;
        }

        var mSeries = request.GetKey(RequestConstants.MonitoredSeriesId) is { } monitoredSeriesId
            ? await services.UnitOfWork.MonitoredSeriesRepository.GetById(monitoredSeriesId, MonitoredSeriesIncludes.Chapters, ct)
            : null;

        var torrentInfo = await services.ScannerService.ParseTorrentFile(request.DownloadUrl, ct);

        var normalizedTitles = GetNormalizedTitles(title, series);
        var seriesFiles = ParseSeriesFiles(request, torrentInfo.Files, normalizedTitles, services.ParserService);
        var (toDownload, unmatchedNewFiles) = FilterFilesToDownload(request, title, seriesFiles, mSeries, services, ct);

        var hasNoDownloadsBecauseMissingMetadata = false;
        if (toDownload.Count == 0 && request.StartImmediately)
        {
            var hasUnmatchedVolumes = unmatchedNewFiles.Any(f => !string.IsNullOrEmpty(services.ParserService.EmptyIfLooseLeafVolume(f.ParseResult.VolumeMarker)));
            if (hasUnmatchedVolumes)
            {
                logger.LogDebug("[{Title}/{Id}] No files to download, likely because upstream metadata is missing. Halting removing to allow for upstream correction", title, request.Id);
                request.StartImmediately = false;
                hasNoDownloadsBecauseMissingMetadata = true;
            }
            else
            {
                logger.LogDebug("[{Title}/{Id}] No files to download, skipping", title, request.Id);
                await acquisitionTracker.FilesFound(ToTarget(request), ToDownloadFiles(seriesFiles, toDownload).ToTrackedFiles(false));
                await acquisitionTracker.Cancelled(ToTarget(request), "Every file is already in the library, not monitored, or a chapter while those are not allowed");
                return;
            }
        }

        logger.LogDebug("[{Title}/{Id}] Found {Count}/{TotalCount} files to download",
            title, request.Id, toDownload.Count, seriesFiles.Count);

        var needsFileFiltering = toDownload.Count != torrentInfo.Files.Count;
        var addUnpaused = request.StartImmediately && !needsFileFiltering;

        ExternalDownload? externalDownload = null;
        var newDownload = false;

        try
        {
            newDownload = await EnsureTorrentAddedAsync(request, paused: !addUnpaused, ct);
            var startedByAdd = newDownload && addUnpaused;

            externalDownload = await SaveExternalDownloadRecord(services.UnitOfWork, request, title, seriesFiles, toDownload, ct);
            await acquisitionTracker.FilesFound(ToTarget(externalDownload), externalDownload.Files.ToTrackedFiles(false));

            if (hasNoDownloadsBecauseMissingMetadata)
            {
                var info = BuildDownloadInfo(request, series, externalDownload);
                services.ConnectionService.CommunicateDownloadInfo(info,
                    new LocalizedText("notifications.missing-metadata.title"),
                    new LocalizedText("notifications.missing-metadata.summary", mSeries?.HardcoverId, mSeries?.MangaBakaId));
            }

            // A torrent that was added before may still skip the files that are wanted now
            if (needsFileFiltering || !newDownload)
            {
                await ApplyTorrentFileFiltersAsync(request.Id, seriesFiles, toDownload, newDownload, ct,
                    required: !hasNoDownloadsBecauseMissingMetadata);
            }

            if (request.StartImmediately)
            {
                if (!startedByAdd)
                {
                    await (await GetClient()).ResumeTorrentsAsync([request.Id], ct);
                }

                externalDownload.State = ContentState.Downloading;
                services.UnitOfWork.ExternalDownloadRepository.Update(externalDownload);
                await services.UnitOfWork.CommitAsync(ct);
            }

            await BroadcastDownloadStartedAsync(services, request, series, externalDownload);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "[{Title}/{Id}] Failed to start download. Aborting", title, request.Id);

            if (externalDownload == null)
            {
                if (newDownload)
                {
                    await RemoveFailedTorrent(services.UnitOfWork, request.Id);
                }
                throw;
            }

            services.ConnectionService.CommunicateDownloadFailure(BuildDownloadInfo(request, series, externalDownload), ex);

            await services.UnitOfWork.ExternalDownloadRepository.DeleteById(externalDownload.Id, ct);
            await acquisitionTracker.Failed(ToTarget(externalDownload), ex.Message);

            if (newDownload)
            {
                await RemoveFailedTorrent(services.UnitOfWork, request.Id);
            }
        }
    }

    /// <summary>
    /// Remove fully failed torrents, so they don't start downloading everything
    /// </summary>
    private async Task RemoveFailedTorrent(IUnitOfWork unitOfWork, string hash)
    {
        try
        {
            if (await unitOfWork.ExternalDownloadRepository.ExistsByExternalId(hash, CancellationToken.None)) return;

            await (await GetClient()).DeleteTorrentsAsync([hash], false);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "[{Id}] Failed to remove the torrent after it could not be started", hash);
        }
    }

    #region Helper Methods

    private static ResolvedServices ResolveServices(IServiceProvider sp) => new(
        sp.GetRequiredService<IMetadataResolver>(),
        sp.GetRequiredService<IParserService>(),
        sp.GetRequiredService<IScannerService>(),
        sp.GetRequiredService<IConnectionService>(),
        sp.GetRequiredService<IMessageService>(),
        sp.GetRequiredService<IUnitOfWork>()
    );

    internal record ResolvedServices(
        IMetadataResolver MetadataResolver,
        IParserService ParserService,
        IScannerService ScannerService,
        IConnectionService ConnectionService,
        IMessageService MessageService,
        IUnitOfWork UnitOfWork);

    internal static string ResolveTitle(DownloadRequestDto request, Series? series, IParserService parser)
    {
        var cFormat = request.Metadata.GetKey(RequestConstants.ContentFormatKey);
        return request.Metadata.GetKey(RequestConstants.TitleOverride)
            .OrNonEmpty(series?.Title, parser.ParseSeries(request.TempTitle, cFormat), request.TempTitle);
    }

    internal static HashSet<string> GetNormalizedTitles(string title, Series? series)
    {
        return new[] { title, series?.Title, series?.LocalizedSeries }
            .WhereNotNull()
            .Select(t => t.ToNormalized())
            .ToHashSet();
    }

    internal static List<ParsedTorrentFile> ParseSeriesFiles(DownloadRequestDto request, IEnumerable<TorrentFile> files, HashSet<string> normalizedTitles, IParserService parser)
    {
        var cFormat = request.Metadata.GetKey(RequestConstants.ContentFormatKey);
        var isGrouped = request.GetKey(RequestConstants.IsGroupedDownload);

        return files
            .Select(f => new ParsedTorrentFile(f, parser.FullParse(f.FileName, cFormat)))
            // Requested files are already matched to the series, possibly on a title that isn't known here
            .WhereIf(isGrouped, pair => request.SourcePaths?.Contains(pair.File.FilePath) == true
                || pair.ParseResult.Series.Any(s => normalizedTitles.Contains(s.ToNormalized())))
            .ToList();
    }

    internal FileFilterResult FilterFilesToDownload(DownloadRequestDto request, string title, List<ParsedTorrentFile> seriesFiles, MonitoredSeries? mSeries, ResolvedServices services, CancellationToken ct)
    {
        var downloadDir = request.SeriesDirectory(title);
        var existingContent = services.ScannerService.ScanDirectory(
            downloadDir, request.GetKey(RequestConstants.ContentFormatKey),
            request.GetKey(RequestConstants.FormatKey), ct);

        var ignoreNonMatched = request.GetKey(RequestConstants.IgnoreNonMatchedVolumes);
        var allowChapters = request.GetKey(RequestConstants.AllowChapterDownloads);
        var parserService = services.ParserService;

        var toDownload = new List<ParsedTorrentFile>();
        var unmatchedNewFiles = new List<ParsedTorrentFile>();

        foreach (var pair in seriesFiles)
        {
            if (request.SourcePaths != null && !request.SourcePaths.Contains(pair.File.FilePath))
            {
                logger.LogTrace("[{Title}/{Id}] Not downloading {FileName}: Not requested", title, request.Id, pair.File.FileName);
                continue;
            }

            if (mSeries != null && request.UpgradePaths.Contains(pair.File.FilePath))
            {
                pair.ReplacesPath = FindReplacedPath(mSeries, pair.ParseResult, parserService);
            }

            if (pair.ReplacesPath == null && !IsFileNew(pair, existingContent, title, request.Id, parserService))
            {
                continue;
            }

            if (mSeries != null)
            {
                var mChapter = parserService.FindMatch(mSeries.Chapters, pair.ParseResult);
                if (mChapter?.Status == MonitoredChapterStatus.NotMonitored)
                {
                    logger.LogTrace("[{Title}/{Id}] Not downloading {FileName}: Chapter not monitored", title, request.Id, pair.File.FileName);
                    continue;
                }

                if (mChapter == null && ignoreNonMatched && mSeries.Chapters.Count > 0)
                {
                    logger.LogTrace("[{Title}/{Id}] Not downloading {FileName}: Unmatched chapter", title, request.Id, pair.File.FileName);
                    unmatchedNewFiles.Add(pair);
                    continue;
                }
            }

            if (!allowChapters && parserService.IsChapter(pair.ParseResult))
            {
                logger.LogTrace("[{Title}/{Id}] Not downloading {FileName}: Chapter downloads are not allowed", title, request.Id, pair.File.FileName);
                continue;
            }

            toDownload.Add(pair);
        }

        return new FileFilterResult(toDownload, unmatchedNewFiles);
    }

    private static string? FindReplacedPath(MonitoredSeries mSeries, IHasPositionMarkers file, IParserService parserService)
    {
        var chapter = parserService.FindMatch(mSeries.Chapters, file);

        return chapter is { Status: MonitoredChapterStatus.Available, FilePath: not null }
            && parserService.CoversFileOf(mSeries.Chapters, chapter, file)
                ? chapter.FilePath
                : null;
    }

    internal bool IsFileNew(ParsedTorrentFile pair, List<OnDiskContent> existingContent, string title, string requestId, IParserService parserService)
    {
        var match = parserService.FindMatch(existingContent, pair.ParseResult);
        if (match == null)
        {
            logger.LogTrace("[{Title}/{Id}] Found new chapter to download: {FileName} - {ParseResult}", title, requestId, pair.File.FileName, pair.ParseResult);
            return true;
        }

        logger.LogTrace("[{Title}/{Id}] Not downloading {FileName}: Already exists as {FileOnDisk}", title, requestId, pair.File.FileName, match.FileName);
        return false;
    }

    internal async Task<bool> EnsureTorrentAddedAsync(DownloadRequestDto request, bool paused, CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var settingsService = scope.ServiceProvider.GetRequiredService<ISettingsService>();

        var downloadDir = await settingsService.GetSettingAsync(ServerSettingKeys.DownloadDir, ct);

        var listRequest = new TorrentListQuery
        {
            Category = MnemaCategory,
            Hashes = [request.Id],
            Tag = request.Provider.ToString(),
        };

        var torrents = await (await GetClient()).GetTorrentsAsync(listRequest, ct);
        if (torrents.Count == 0)
        {
            if (string.IsNullOrEmpty(request.DownloadUrl))
            {
                throw new MnemaException("No download url found, cannot start torrent download");
            }

            var addRequest = new AddTorrentUrlsRequest(new Uri(request.DownloadUrl))
            {
                Category = MnemaCategory,
                Tags = [request.Provider.ToString()],
                // Scope downloads to our own paths. qBittorrent resolves relative paths against its own directory, not ours
                DownloadFolder = Path.GetFullPath(Path.Join(downloadDir, BuildInfo.AppName)),
                Paused = paused,
            };

            await (await GetClient()).AddTorrentsAsync(addRequest, ct);
        }

        return torrents.Count == 0;
    }

    internal static async Task<ExternalDownload> SaveExternalDownloadRecord(IUnitOfWork uow, DownloadRequestDto request, string title, List<ParsedTorrentFile> seriesFiles, List<ParsedTorrentFile> toDownload, CancellationToken ct)
    {
        var externalDownload = new ExternalDownload
        {
            Id = Guid.NewGuid(),
            ExternalId = request.Id,
            Title = title,
            Provider = request.Provider,
            Metadata = request.Metadata,
            BaseDir = request.BaseDir,
            State = ContentState.Waiting,
            Files = ToDownloadFiles(seriesFiles, toDownload),
            // May have been removed from the history before the download started
            AcquiredReleaseId = await uow.AcquiredReleaseRepository.Exists(request.AcquiredReleaseId, ct) ? request.AcquiredReleaseId : null,
        };

        externalDownload.Metadata.SetKey(RequestConstants.ExternalDownloadId, externalDownload.Id);

        uow.ExternalDownloadRepository.Add(externalDownload);
        await uow.CommitAsync(ct);

        return externalDownload;
    }

    private static List<DownloadFile> ToDownloadFiles(List<ParsedTorrentFile> seriesFiles, List<ParsedTorrentFile> toDownload) => seriesFiles
        .Select(pair => new DownloadFile
        {
            FileName = pair.File.FileName,
            FullPath = pair.File.FilePath,
            FileSize =  pair.File.FileSize,
            VolumeMarker = pair.ParseResult.VolumeMarker,
            ChapterMarker = pair.ParseResult.ChapterMarker,
            Selected = toDownload.Contains(pair),
            ReplacesPath = pair.ReplacesPath,
        })
        .ToList();

    internal async Task ApplyTorrentFileFiltersAsync(string requestId, List<ParsedTorrentFile> seriesFiles, List<ParsedTorrentFile> toDownload, bool newDownload, CancellationToken ct, bool required = true)
    {
        // Give qbit time to parse .torrent metadata
        await Task.Delay(TorrentPollInterval, ct);

        var pathsToDownload = toDownload.Select(c => c.File.FilePath).ToList();

        var applied = await FilterContent(requestId, currentlySelected =>
        {
            if (newDownload) return pathsToDownload;

            var allSeriesPaths = seriesFiles.Select(p => p.File.FilePath);

            return currentlySelected
                .Except(allSeriesPaths)
                .Concat(pathsToDownload)
                .ToList();
        }, NewTorrentAttempts, ct);

        if (!applied && required)
        {
            throw new MnemaException($"qBittorrent did not return any files for torrent {requestId}. Refusing to start an unfiltered download");
        }
    }

    internal static DownloadInfo BuildDownloadInfo(DownloadRequestDto request, Series? series, ExternalDownload externalDownload)
    {
        var totalSize = externalDownload.TotalFileSize.AsHumanReadableSize();
        var toDownloadSize = externalDownload.SelectedFileSize.AsHumanReadableSize();

        return new DownloadInfo
        {
            Provider = request.Provider,
            Id = externalDownload.Id.ToString(),
            ContentState = externalDownload.State,
            Name = externalDownload.Title,
            Description = series?.Summary,
            ImageUrl = series?.CoverUrl,
            RefUrl = series?.RefUrl,
            Size = toDownloadSize,
            ReDownloadSize = string.Empty,
            TotalSize = totalSize,
            Downloading = request.StartImmediately,
            Progress = 0,
            Estimated = 0,
            SpeedType = SpeedType.Bytes,
            Speed = 0,
            DownloadDir = request.SeriesDirectory(externalDownload.Title),
            MonitoredSeriesId = request.GetKey(RequestConstants.MonitoredSeriesId),
            AllowedActions = ContentActions.ForTorrent(externalDownload.State, externalDownload.Files.Count > 0),
        };
    }

    internal static async Task BroadcastDownloadStartedAsync(ResolvedServices services, DownloadRequestDto request, Series? series, ExternalDownload externalDownload)
    {
        var info = BuildDownloadInfo(request, series, externalDownload);

        await services.MessageService.AddContent(info);

        if (request.StartImmediately)
            services.ConnectionService.CommunicateDownloadStarted(info);
    }

    internal record ParsedTorrentFile(TorrentFile File, ParseResult ParseResult)
    {
        /// <summary>
        /// User path of the file in the library this one replaces
        /// </summary>
        public string? ReplacesPath { get; set; }
    }

    internal record FileFilterResult(List<ParsedTorrentFile> ToDownload, List<ParsedTorrentFile> UnmatchedNewFiles);

    #endregion
}
