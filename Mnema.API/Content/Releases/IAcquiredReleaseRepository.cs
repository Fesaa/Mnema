using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Mnema.Common;
using Mnema.Models.DTOs.Content;
using Mnema.Models.Entities.Content;

namespace Mnema.API.Content.Releases;

public interface IAcquiredReleaseRepository
{
    Task<PagedList<ContentReleaseDto>> GetReleases(string? query, PaginationParams paginationParams, CancellationToken cancellationToken);
    Task Delete(Guid id, CancellationToken cancellationToken);

    /// <summary>
    /// Returns the ids that are not already present in the database
    /// </summary>
    /// <param name="releaseIds"></param>
    /// <param name="cancellationToken"></param>
    /// <returns></returns>
    Task<HashSet<string>> FilterReleases(List<string> releaseIds, CancellationToken cancellationToken = default);

    /// <summary>
    /// Adds the releases, unlinking those for which the monitored series has been deleted in the meantime
    /// </summary>
    /// <param name="releases"></param>
    /// <param name="cancellationToken"></param>
    Task AddRangeAsync(ICollection<AcquiredRelease> releases, CancellationToken cancellationToken = default);
}
