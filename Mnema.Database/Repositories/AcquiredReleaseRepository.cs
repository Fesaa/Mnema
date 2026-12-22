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

namespace Mnema.Database.Repositories;

public class AcquiredReleaseRepository(MnemaDataContext ctx, IMapper mapper): IAcquiredReleaseRepository
{
    public Task<PagedList<ContentReleaseDto>> GetReleases(string? query, PaginationParams paginationParams,
        CancellationToken cancellationToken)
    {
        query = query?.ToLower();

        return ctx.AcquiredReleases
            .WhereIf(!string.IsNullOrEmpty(query), r => EF.Functions.Like(r.ReleaseId.ToLower(), $"%{query}%")
            || EF.Functions.Like(r.Title.ToLower(), $"%{query}%")
            || (r.MonitoredSeries != null && EF.Functions.Like(r.MonitoredSeries.Title.ToLower(), $"%{query}%")))
            .ProjectTo<ContentReleaseDto>(mapper.ConfigurationProvider)
            .OrderByDescending(r => r.CreatedUtc)
            .AsPagedList(paginationParams, cancellationToken);
    }

    public Task Delete(Guid id, CancellationToken cancellationToken)
    {
        return ctx.AcquiredReleases
            .Where(r => r.Id == id)
            .ExecuteDeleteAsync(cancellationToken);
    }

    public async Task<HashSet<string>> FilterReleases(List<string> releaseIds, CancellationToken cancellationToken = default)
    {
        var idsOnDatabase = await ctx.AcquiredReleases
            .Where(r => releaseIds.Contains(r.ReleaseId))
            .Select(r => r.ReleaseId)
            .ToListAsync(cancellationToken);

        return releaseIds.Except(idsOnDatabase).ToHashSet();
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
}
