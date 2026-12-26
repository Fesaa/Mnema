using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Mnema.Common;
using Mnema.Models.DTOs.Content;
using Mnema.Models.Entities.Content;
using Mnema.Models.Publication;

namespace Mnema.API.Content.Releases;

public interface IAcquiredReleaseRepository
{
    Task<PagedList<AcquiredReleaseDto>> GetReleases(string? query, AcquisitionState? state, PaginationParams paginationParams, CancellationToken cancellationToken);
    Task<List<AcquisitionStateCountDto>> GetStateCounts(string? query, CancellationToken cancellationToken);
    Task Delete(Guid id, CancellationToken cancellationToken);
    Task<bool> Exists(Guid? id, CancellationToken cancellationToken);

    /// <summary>
    /// Returns the ids that are not already present in the database
    /// </summary>
    /// <param name="releaseIds"></param>
    /// <param name="allowImported">Also return releases that were imported, only a part of them may have been downloaded</param>
    /// <param name="cancellationToken"></param>
    /// <returns></returns>
    Task<HashSet<string>> FilterReleases(List<string> releaseIds, bool allowImported, CancellationToken cancellationToken = default);

    /// <summary>
    /// Adds the releases, unlinking those for which the monitored series has been deleted in the meantime
    /// </summary>
    /// <param name="releases"></param>
    /// <param name="cancellationToken"></param>
    Task AddRangeAsync(ICollection<AcquiredRelease> releases, CancellationToken cancellationToken = default);

    Task Discard(AcquiredRelease release, CancellationToken cancellationToken = default);
    Task<List<AcquiredRelease>> GetForDownload(AcquisitionTarget target, CancellationToken cancellationToken = default);
    Task<AcquiredRelease?> GetWithFiles(Guid id, CancellationToken cancellationToken = default);
    Task<CurrentFile?> GetCurrentFile(string path, CancellationToken cancellationToken = default);
    Task<List<PendingFile>> GetPendingFiles(List<Guid> monitoredSeriesIds, CancellationToken cancellationToken = default);
    Task MarkSuperseded(List<string> paths, List<Guid> byReleaseIds, CancellationToken cancellationToken = default);
    Task UpdateImportedPath(string currentPath, string newPath, CancellationToken cancellationToken = default);
    Task<IReadOnlyDictionary<string, Guid>> GetImportedFileIds(List<string> paths, CancellationToken cancellationToken = default);
    Task LinkChapters(List<string> paths, CancellationToken cancellationToken = default);
    Task<List<TorrentFileName>> GetTorrentFileNames(CancellationToken cancellationToken = default);
    Task FailInterrupted(DateTime beforeUtc, string reason, CancellationToken cancellationToken = default);
    Task<int> DeleteLostTorrents(CancellationToken cancellationToken = default);
}

public sealed record PendingFile(Guid MonitoredSeriesId, string VolumeMarker, string ChapterMarker) : IHasPositionMarkers;
public sealed record TorrentFileName(string FileName, string ReleaseTitle);
