using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AutoMapper;
using AutoMapper.QueryableExtensions;
using Microsoft.EntityFrameworkCore;
using Mnema.API.Content.Releases;
using Mnema.Common;
using Mnema.Database.Extensions;
using Mnema.Models.DTOs.Content;
using Mnema.Models.Entities.Content;
using Mnema.Models.Enums;

namespace Mnema.Database.Repositories;

public class AcquiredReleaseRepository(MnemaDataContext ctx, IMapper mapper): IAcquiredReleaseRepository
{
    public Task<PagedList<AcquiredReleaseDto>> GetReleases(string? query, AcquisitionState? state,
        PaginationParams paginationParams, CancellationToken cancellationToken)
    {
        return Search(query)
            .WhereIf(state != null, r => r.State == state)
            .ProjectTo<AcquiredReleaseDto>(mapper.ConfigurationProvider)
            .OrderByDescending(r => r.CreatedUtc)
            .ThenBy(r => r.Id)
            .AsPagedList(paginationParams, cancellationToken);
    }

    public Task<List<AcquisitionStateCountDto>> GetStateCounts(string? query, CancellationToken cancellationToken)
    {
        return Search(query)
            .GroupBy(r => r.State)
            .Select(g => new AcquisitionStateCountDto(g.Key, g.Count()))
            .ToListAsync(cancellationToken);
    }

    private IQueryable<AcquiredRelease> Search(string? query)
    {
        query = query?.ToLower();

        return ctx.AcquiredReleases
            .WhereIf(!string.IsNullOrEmpty(query), r => EF.Functions.Like(r.ReleaseId.ToLower(), $"%{query}%")
            || EF.Functions.Like(r.Title.ToLower(), $"%{query}%")
            || (r.MonitoredSeries != null && EF.Functions.Like(r.MonitoredSeries.Title.ToLower(), $"%{query}%")));
    }

    public Task Delete(Guid id, CancellationToken cancellationToken)
    {
        return ctx.AcquiredReleases
            .Where(r => r.Id == id)
            .ExecuteDeleteAsync(cancellationToken);
    }

    public async Task<bool> Exists(Guid? id, CancellationToken cancellationToken)
    {
        return id != null && await ctx.AcquiredReleases.AnyAsync(r => r.Id == id, cancellationToken);
    }

    public async Task<HashSet<string>> FilterReleases(List<string> releaseIds, bool allowImported, CancellationToken cancellationToken = default)
    {
        var known = await ctx.AcquiredReleases
            .Where(r => releaseIds.Contains(r.ReleaseId))
            .Select(r => new { r.ReleaseId, r.State, r.CreatedUtc })
            .ToListAsync(cancellationToken);

        var blocked = known
            .GroupBy(r => r.ReleaseId)
            .Where(g => !allowImported || g.MaxBy(r => r.CreatedUtc)!.State != AcquisitionState.Imported)
            .Select(g => g.Key);

        return releaseIds.Except(blocked).ToHashSet();
    }

    public async Task AddRangeAsync(ICollection<AcquiredRelease> releases, CancellationToken cancellationToken = default)
    {
        var seriesIds = releases
            .Select(r => r.MonitoredSeriesId)
            .OfType<Guid>()
            .Distinct()
            .ToList();

        var existingIds = await ctx.MonitoredSeries
            .Where(s => seriesIds.Contains(s.Id))
            .Select(s => s.Id)
            .ToHashSetAsync(cancellationToken);

        foreach (var release in releases.Where(r => r.MonitoredSeriesId is { } id && !existingIds.Contains(id)))
        {
            release.MonitoredSeriesId = null;
        }

        ctx.AcquiredReleases.AddRange(releases);
    }

    public Task Discard(AcquiredRelease release, CancellationToken cancellationToken = default)
    {
        var entry = ctx.Entry(release);
        var isSaved = entry.State is not (EntityState.Added or EntityState.Detached);

        foreach (var file in release.Files.ToList())
        {
            ctx.Entry(file).State = EntityState.Detached;
        }

        entry.State = EntityState.Detached;

        return isSaved ? Delete(release.Id, cancellationToken) : Task.CompletedTask;
    }

    public Task<List<AcquiredRelease>> GetForDownload(AcquisitionTarget target, CancellationToken cancellationToken = default)
    {
        return ctx.AcquiredReleases
            .Include(r => r.Files)
            .Where(r => r.Id == target.ReleaseId
                || (r.State == AcquisitionState.Pending
                    && r.Provider == target.Provider
                    && r.ExternalId == target.ExternalId
                    && (target.MonitoredSeriesId == null || r.MonitoredSeriesId == target.MonitoredSeriesId)))
            .OrderBy(r => r.CreatedUtc)
            .ToListAsync(cancellationToken);
    }

    public Task<AcquiredRelease?> GetWithFiles(Guid id, CancellationToken cancellationToken = default)
    {
        return ctx.AcquiredReleases
            .AsNoTracking()
            .Include(r => r.Files)
            .FirstOrDefaultAsync(r => r.Id == id, cancellationToken);
    }

    public Task<CurrentFile?> GetCurrentFile(string path, CancellationToken cancellationToken = default)
    {
        return ctx.AcquiredFiles
            .Where(f => f.State == AcquiredFileState.Imported
                && f.ImportedPath == path
                && ProviderExtensions.TorrentProviders.Contains(f.AcquiredRelease.Provider))
            .OrderByDescending(f => f.AcquiredRelease.CreatedUtc)
            .Select(f => new CurrentFile
            {
                FileName = f.FileName,
                ReleaseTitle = f.AcquiredRelease.Title,
                FileSize = f.FileSize,
                VolumeMarker = f.VolumeMarker,
                ChapterMarker = f.ChapterMarker,
            })
            .FirstOrDefaultAsync(cancellationToken);
    }

    public Task<List<PendingFile>> GetPendingFiles(List<Guid> monitoredSeriesIds, CancellationToken cancellationToken = default)
    {
        // The download is queued first, without this a release would wait forever if that got lost
        var queuedAfter = DateTime.UtcNow.AddHours(-1);

        return ctx.AcquiredFiles
            .Where(f => f.State == AcquiredFileState.Pending
                && f.AcquiredRelease.State == AcquisitionState.Pending
                && f.AcquiredRelease.MonitoredSeriesId != null
                && monitoredSeriesIds.Contains(f.AcquiredRelease.MonitoredSeriesId.Value)
                && (!ProviderExtensions.TorrentProviders.Contains(f.AcquiredRelease.Provider)
                    || f.AcquiredRelease.CreatedUtc > queuedAfter
                    || ctx.ExternalDownloads.Any(d => d.ExternalId == f.AcquiredRelease.ExternalId)))
            .Select(f => new PendingFile(f.AcquiredRelease.MonitoredSeriesId!.Value, f.VolumeMarker, f.ChapterMarker))
            .ToListAsync(cancellationToken);
    }

    public Task<List<TorrentFileName>> GetTorrentFileNames(CancellationToken cancellationToken = default)
    {
        return ctx.AcquiredFiles
            .Where(f => ProviderExtensions.TorrentProviders.Contains(f.AcquiredRelease.Provider))
            .Select(f => new TorrentFileName(f.FileName, f.AcquiredRelease.Title))
            .Distinct()
            .ToListAsync(cancellationToken);
    }

    public Task MarkSuperseded(List<string> paths, List<Guid> byReleaseIds, CancellationToken cancellationToken = default)
    {
        return ctx.AcquiredFiles
            .Where(f => f.State == AcquiredFileState.Imported
                && f.ImportedPath != null
                && paths.Contains(f.ImportedPath)
                && !byReleaseIds.Contains(f.AcquiredReleaseId))
            .ExecuteUpdateAsync(s => s.SetProperty(f => f.State, AcquiredFileState.Superseded), cancellationToken);
    }

    public async Task UpdateImportedPath(string currentPath, string newPath, CancellationToken cancellationToken = default)
    {
        // Whatever was imported here before is gone
        await MarkSuperseded([newPath], [], cancellationToken);

        await ctx.AcquiredFiles
            .Where(f => f.State == AcquiredFileState.Imported && f.ImportedPath == currentPath)
            .ExecuteUpdateAsync(s => s.SetProperty(f => f.ImportedPath, newPath), cancellationToken);
    }

    public async Task<IReadOnlyDictionary<string, Guid>> GetImportedFileIds(List<string> paths, CancellationToken cancellationToken = default)
    {
        var files = await ctx.AcquiredFiles
            .Where(f => f.State == AcquiredFileState.Imported && f.ImportedPath != null && paths.Contains(f.ImportedPath))
            .OrderByDescending(f => f.AcquiredRelease.CreatedUtc)
            .Select(f => new { f.Id, Path = f.ImportedPath! })
            .ToListAsync(cancellationToken);

        return files
            .DistinctBy(f => f.Path)
            .ToDictionary(f => f.Path, f => f.Id);
    }

    public Task LinkChapters(List<string> paths, CancellationToken cancellationToken = default)
    {
        return ctx.MonitoredChapters
            .Where(c => c.FilePath != null && paths.Contains(c.FilePath))
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.AcquiredFileId, c => ctx.AcquiredFiles
                .Where(f => f.State == AcquiredFileState.Imported && f.ImportedPath == c.FilePath)
                .OrderByDescending(f => f.AcquiredRelease.CreatedUtc)
                .Select(f => (Guid?)f.Id)
                .FirstOrDefault()), cancellationToken);
    }

    public Task FailInterrupted(DateTime beforeUtc, string reason, CancellationToken cancellationToken = default)
    {
        return ctx.AcquiredReleases
            .Where(r => r.State == AcquisitionState.Pending && !ProviderExtensions.TorrentProviders.Contains(r.Provider) && r.CreatedUtc < beforeUtc)
            .ExecuteUpdateAsync(s => s
                .SetProperty(r => r.State, AcquisitionState.Failed)
                .SetProperty(r => r.FailureReason, reason)
                .SetProperty(r => r.LastModifiedUtc, DateTime.UtcNow), cancellationToken);
    }

    public Task<int> DeleteLostTorrents(CancellationToken cancellationToken = default)
    {
        return ctx.AcquiredReleases
            .Where(r => r.State == AcquisitionState.Pending && ProviderExtensions.TorrentProviders.Contains(r.Provider))
            .Where(r => !ctx.ExternalDownloads.Any(d => d.AcquiredReleaseId == r.Id
                || (r.ReleaseId == r.ExternalId && d.ExternalId == r.ExternalId)))
            .ExecuteDeleteAsync(cancellationToken);
    }
}
