using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Hangfire;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Mnema.API.Data;
using Mnema.API.Notifications;
using Mnema.Common.Exceptions;
using Mnema.Integrations.QBittorrent;
using Mnema.Models.DTOs.Content;
using Mnema.Models.Entities.Content;

namespace Mnema.Providers.Managers.QBit;

internal partial class QBitContentManager
{

    private static readonly IReadOnlyList<TorrentState> UploadStates = [
        TorrentState.Uploading, TorrentState.ForcedUpload, TorrentState.StalledUpload,
        TorrentState.PausedUpload, TorrentState.QueuedUpload,
    ];

    public async Task TorrentWatcher(CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();

        var messageService = scope.ServiceProvider.GetRequiredService<IMessageService>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        var downloads = (await unitOfWork.ExternalDownloadRepository.GetAll(cancellationToken))
            .GroupBy(d => d.ExternalId)
            .ToDictionary(g => g.Key, g => g.ToList());

        if (downloads.Count == 0)
        {
            return;
        }

        IReadOnlyList<TorrentInfo> torrents;
        try
        {
            var listQuery = new TorrentListQuery { Category = MnemaCategory };
            torrents = await (await GetClient()).GetTorrentsAsync(listQuery, cancellationToken);
        }
        catch (Exception ex) when (ex is HttpRequestException or MnemaException)
        {
            return;
        }

        if (torrents.Count == 0)
        {
            return;
        }

        var content = torrents
            .Where(t => downloads.ContainsKey(t.Hash))
            .SelectMany(t => downloads[t.Hash].Select(ed => new ExternalDownloadContent(ed, t)))
            .ToList();

        // A torrent may be in an upload state if 0 files are selected. Filter on progress
        var toProcessFinishedContentHashes = content
            .Where(c => c.TorrentInfo is { Progress: > 0 } torrent && UploadStates.Contains(torrent.State))
            .Where(c => !CleanupTorrents.ContainsKey(c.Id))
            .Where(c => c.State != ContentState.Waiting) // Still being added
            .Select(c => c.Id)
            .ToHashSet();

        await messageService.BulkContentInfoUpdate(content.Select(t => t.DownloadInfo).ToArray());

        foreach (var id in toProcessFinishedContentHashes)
        {
            if (!await HasFinishedDownload(id, downloads[id], cancellationToken)) continue;
            if (!CleanupTorrents.TryAdd(id, true)) continue;

            try
            {
                BackgroundJob.Enqueue(() => CleanupTorrent(id, CancellationToken.None));
            }
            catch (Exception ex)
            {
                CleanupTorrents.TryRemove(id, out _);
                logger.LogError(ex, "Failed to enqueue cleanup for torrent {Hash}", id);
            }
        }
    }

    private async Task<bool> HasFinishedDownload(string hash, List<ExternalDownload> downloads, CancellationToken cancellationToken)
    {
        try
        {
            var files = await (await GetClient()).GetTorrentContentsAsync(hash, cancellationToken);

            return downloads.Any(d => d.State != ContentState.Waiting && HasFinishedFiles(d, files));
        }
        catch (Exception ex) when (ex is HttpRequestException or MnemaException)
        {
            return false;
        }
    }
}
