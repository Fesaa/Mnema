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

public class ChapterPurchaseRepository(MnemaDataContext ctx, IMapper mapper): IChapterPurchaseRepository
{
    public Task<PagedList<ChapterPurchaseDto>> GetPurchases(string? query, ChapterPurchaseState? state,
        PaginationParams paginationParams, CancellationToken cancellationToken = default)
    {
        return Search(query)
            .WhereIf(state != null, p => p.State == state)
            .ProjectTo<ChapterPurchaseDto>(mapper.ConfigurationProvider)
            .OrderByDescending(p => p.CreatedUtc)
            .ThenByDescending(p => p.Order)
            .ThenBy(p => p.Id)
            .AsPagedList(paginationParams, cancellationToken);
    }

    public Task<List<ChapterPurchaseStateCountDto>> GetStateCounts(string? query, CancellationToken cancellationToken = default)
    {
        return Search(query)
            .GroupBy(p => p.State)
            .Select(g => new ChapterPurchaseStateCountDto(g.Key, g.Count()))
            .ToListAsync(cancellationToken);
    }

    private IQueryable<ChapterPurchase> Search(string? query)
    {
        query = query?.ToLower();

        return ctx.ChapterPurchases
            .Where(p => p.State != ChapterPurchaseState.Baseline)
            .WhereIf(!string.IsNullOrEmpty(query), p => EF.Functions.Like(p.Title.ToLower(), $"%{query}%")
                || EF.Functions.Like(p.SeriesTitle.ToLower(), $"%{query}%"));
    }

    public Task<ChapterPurchase?> GetBaseline(Guid monitoredSeriesId, CancellationToken cancellationToken = default)
    {
        return ctx.ChapterPurchases
            .Where(p => p.MonitoredSeriesId == monitoredSeriesId && p.State == ChapterPurchaseState.Baseline)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public Task DeleteOtherBaselines(Provider provider, IReadOnlyCollection<Guid> monitoredSeriesIds, CancellationToken cancellationToken = default)
    {
        return ctx.ChapterPurchases
            .Where(p => p.Provider == provider && p.State == ChapterPurchaseState.Baseline)
            .Where(p => p.MonitoredSeriesId == null || !monitoredSeriesIds.Contains(p.MonitoredSeriesId.Value))
            .ExecuteDeleteAsync(cancellationToken);
    }

    public void AddRange(IEnumerable<ChapterPurchase> purchases)
    {
        ctx.ChapterPurchases.AddRange(purchases);
    }
}
