using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Mnema.API.Content.Releases;
using Mnema.Models.Entities.Content;
using Mnema.Models.Enums;

namespace Mnema.Database.Repositories;

public class ChapterPurchaseRepository(MnemaDataContext ctx): IChapterPurchaseRepository
{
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
            .Where(p => !monitoredSeriesIds.Contains(p.MonitoredSeriesId))
            .ExecuteDeleteAsync(cancellationToken);
    }

    public void AddRange(IEnumerable<ChapterPurchase> purchases)
    {
        ctx.ChapterPurchases.AddRange(purchases);
    }
}
