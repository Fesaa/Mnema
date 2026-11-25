using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Mnema.Common;
using Mnema.Models.DTOs.Content;
using Mnema.Models.Entities.Content;
using Mnema.Models.Enums;

namespace Mnema.API;

public interface IReleaseFilterRuleRepository : IEntityRepository<ReleaseFilterRule, ReleaseFilterRuleDto>
{
    /// <summary>
    ///     All enabled rules that apply to the given provider (provider specific + global), ordered for evaluation
    /// </summary>
    Task<List<ReleaseFilterRule>> GetEnabledForProvider(Provider provider, CancellationToken ct = default);

    /// <summary>
    ///     Paged DTOs in evaluation order (Order, then oldest first) instead of the default id order,
    ///     so the UI list matches the order used by the pipeline
    /// </summary>
    Task<PagedList<ReleaseFilterRuleDto>> GetAllDtosPagedOrdered(PaginationParams paginationParams, CancellationToken ct = default);
}

public interface IReleaseDecisionRepository : IEntityRepository<ReleaseDecision, ReleaseDecisionDto>
{
    Task<List<ReleaseDecision>> GetForRelease(Provider provider, string releaseId, CancellationToken ct = default);
}
