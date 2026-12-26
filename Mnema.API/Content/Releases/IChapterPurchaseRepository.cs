using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Mnema.Models.Entities.Content;
using Mnema.Models.Enums;

namespace Mnema.API.Content.Releases;

public interface IChapterPurchaseRepository
{
    Task<ChapterPurchase?> GetBaseline(Guid monitoredSeriesId, CancellationToken cancellationToken = default);
    Task DeleteOtherBaselines(Provider provider, IReadOnlyCollection<Guid> monitoredSeriesIds, CancellationToken cancellationToken = default);

    void AddRange(IEnumerable<ChapterPurchase> purchases);
}
