using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Hangfire;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Mnema.API.Connections;
using Mnema.API.Content.Downloads;
using Mnema.API.Data;
using Mnema.API.Monitoring;
using Mnema.API.Notifications;
using Mnema.API.Scheduling;
using Mnema.Common.Extensions;
using Mnema.Integrations.QBittorrent;
using Mnema.Models.DTOs.Content;
using Mnema.Models.Entities.Content;
using Mnema.Providers.Extensions;

namespace Mnema.Providers.Managers.QBit;

internal partial class QBitContentManager
{

    internal readonly ConcurrentDictionary<string, bool> CleanupTorrents = [];

    [AutomaticRetry(Attempts = 0)]
    [Queue(HangfireQueue.TorrentCleanup)]
    [DisableConcurrentExecution(timeoutInSeconds: 86400 * 2)]
    public async Task CleanupTorrent(string hash, CancellationToken ct)
    {
        try
        {
            var (torrentInfo, externalDownloads) = await GetLinkedDownloads(hash, ct);
            if (externalDownloads.Count == 0)
                return;

            using var scope = scopeFactory.CreateScope();
            var unitOfWork = scope.GetRequiredService<IUnitOfWork>();
            var connectionService = scope.GetRequiredService<IConnectionService>();

            var torrentFiles = await (await GetClient()).GetTorrentContentsAsync(hash, ct);

            foreach (var externalDownload in externalDownloads)
            {
                if (externalDownload.IsErrored)
                {
                    logger.LogTrace("Skipping over {Title} as it's in an errored state", externalDownload.Title);
                    continue;
                }

                // Clean-up is queued on hash, so grouped downloads may be cleaned up while not every part has finished
                if (externalDownload.State == ContentState.Waiting)
                {
                    logger.LogDebug("[{Title}/{Id}] Skipping cleanup as the download is still waiting", externalDownload.Title, externalDownload.ExternalId);
                    continue;
                }

                if (!HasFinishedFiles(externalDownload, torrentFiles))
                {
                    logger.LogDebug("[{Title}/{Id}] Skipping cleanup as not every file has finished downloading", externalDownload.Title, externalDownload.ExternalId);
                    continue;
                }

                var sw = Stopwatch.StartNew();
                string? error = null;

                try
                {
                    await CleanupExternalDownload(torrentInfo, externalDownload, ct);
                }
                catch (Exception ex)
                {
                    error = ex.Message;
                    logger.LogError(ex, "Failed to cleanup external download {Title} - {TorrentHash}", externalDownload.Title, externalDownload.ExternalId);

                    var downloadInfo = new ExternalDownloadContent(externalDownload, torrentInfo).DownloadInfo;
                    connectionService.CommunicateDownloadFailure(downloadInfo, ex);
                }
                finally
                {
                    // The import loads its own copy, and saves the progress on there
                    var imported = await unitOfWork.ExternalDownloadRepository.GetById(externalDownload.Id, ct) ?? externalDownload;
                    var replacedPaths = imported.Files
                        .Where(f => f.ImportedPath != null)
                        .Select(f => f.ReplacesPath)
                        .OfType<string>()
                        .ToList();
                    await acquisitionTracker.Finished(ToTarget(externalDownload), imported.Files.ToTrackedFiles(true), error, replacedPaths);

                    var monitoredSeriesId = externalDownload.GetKey(RequestConstants.MonitoredSeriesId);
                    if (monitoredSeriesId != null)
                    {
                        BackgroundJob.Enqueue<IMonitoredSeriesService>(s => s.EnrichWithMetadata(monitoredSeriesId.Value, CancellationToken.None));
                    }

                    await unitOfWork.ExternalDownloadRepository.DeleteById(externalDownload.Id, ct);
                }

                logger.LogInformation("[{Title}/{Id}] Cleaned up in {Elapsed}",  externalDownload.Title, externalDownload.ExternalId, sw.Elapsed.ToReadableString());
            }
        }
        finally
        {
            CleanupTorrents.TryRemove(hash, out _);
        }
    }

    internal static bool HasFinishedFiles(ExternalDownload externalDownload, IReadOnlyList<TorrentContent> torrentFiles)
    {
        var wanted = externalDownload.Files
            .Where(f => f is { Selected: true, Processed: false })
            .Select(f => f.FullPath)
            .ToHashSet();

        if (wanted.Count == 0) return true;
        if (torrentFiles.Count == 0) return false;

        // Files that were deselected in qBittorrent itself will never finish
        return !torrentFiles.Any(f => wanted.Contains(f.Name) && f.Priority != TorrentContentPriority.Skip && f.Progress < 1);
    }

    internal async Task CleanupExternalDownload(TorrentInfo torrent, ExternalDownload externalDownload, CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var cleanupService = scope.GetRequiredService<ICleanupService>();
        var messageService = scope.GetRequiredService<IMessageService>();
        var connectionService = scope.GetRequiredService<IConnectionService>();
        var unitOfWork = scope.GetRequiredService<IUnitOfWork>();

        var content = new ExternalDownloadContent(externalDownload, torrent);

        externalDownload.State = ContentState.Cleanup;
        unitOfWork.ExternalDownloadRepository.Update(externalDownload);
        await unitOfWork.CommitAsync(ct);

        await messageService.StateUpdate(externalDownload.Id.ToString(), ContentState.Cleanup);

        await cleanupService.CleanupAsync(content, ct);

        await messageService.DeleteContent(externalDownload.Id.ToString());
        connectionService.CommunicateDownloadFinished(content.DownloadInfo);
    }

    internal async Task<(TorrentInfo torrentInfo, List<ExternalDownload> externalDownloads)> GetLinkedDownloads(string hash, CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        var externalDownloads = await unitOfWork.ExternalDownloadRepository.GetByExternalId(hash, ct);
        if (externalDownloads.Count == 0) return (null!, []);

        var query = new TorrentListQuery { Category = MnemaCategory, Hashes = [hash] };
        var torrents = await (await GetClient()).GetTorrentsAsync(query, ct);

        var torrentInfo = torrents.FirstOrDefault(t => t.Hash == hash);

        if (torrentInfo == null)
        {
            logger.LogWarning("Torrent to get no longer exists on the integration: {Id}", hash);

            await unitOfWork.ExternalDownloadRepository.DeleteByExternalId(hash, ct);
            foreach (var externalDownload in externalDownloads)
            {
                await acquisitionTracker.Cancelled(ToTarget(externalDownload), "The torrent was removed from the download client");
            }

            return (null!, []);
        }

        return (torrentInfo, externalDownloads);
    }

}
