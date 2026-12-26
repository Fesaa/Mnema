using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Mnema.Common;
using Mnema.Models.DTOs.Content;
using Mnema.Models.Entities.Content;
using Mnema.Models.Enums;

namespace Mnema.API.Content.Releases;

public interface IChapterPurchaseRepository
{
    /// <summary>
    /// Newest first, does not include the baselines
    /// </summary>
    Task<PagedList<ChapterPurchaseDto>> GetPurchases(string? query, ChapterPurchaseState? state, PaginationParams paginationParams, CancellationToken cancellationToken = default);
    Task<List<ChapterPurchaseStateCountDto>> GetStateCounts(string? query, CancellationToken cancellationToken = default);

    Task<ChapterPurchase?> GetBaseline(Guid monitoredSeriesId, CancellationToken cancellationToken = default);
    Task DeleteOtherBaselines(Provider provider, IReadOnlyCollection<Guid> monitoredSeriesIds, CancellationToken cancellationToken = default);

    void AddRange(IEnumerable<ChapterPurchase> purchases);
}
