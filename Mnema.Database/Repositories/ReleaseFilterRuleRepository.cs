using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AutoMapper;
using AutoMapper.QueryableExtensions;
using Microsoft.EntityFrameworkCore;
using Mnema.API;
using Mnema.Common;
using Mnema.Database.Extensions;
using Mnema.Models.DTOs.Content;
using Mnema.Models.Entities.Content;
using Mnema.Models.Enums;

namespace Mnema.Database.Repositories;

public class ReleaseFilterRuleRepository(MnemaDataContext ctx, IMapper mapper)
    : AbstractEntityEntityRepository<ReleaseFilterRule, ReleaseFilterRuleDto>(ctx, mapper), IReleaseFilterRuleRepository
{
    public Task<List<ReleaseFilterRule>> GetEnabledForProvider(Provider provider, CancellationToken ct = default)
    {
        return ctx.ReleaseFilterRules
            .Where(r => r.Enabled && (r.Provider == null || r.Provider == provider))
            .OrderBy(r => r.Order)
            .ThenBy(r => r.CreatedUtc)
            .ToListAsync(ct);
    }

    public async Task<PagedList<ReleaseFilterRuleDto>> GetAllDtosPagedOrdered(PaginationParams paginationParams, CancellationToken ct = default)
    {
        var paged = await ctx.ReleaseFilterRules
            .OrderBy(r => r.Order)
            .ThenBy(r => r.CreatedUtc)
            .AsPagedList(paginationParams, ct);

        return paged.Map(rule => mapper.Map<ReleaseFilterRuleDto>(rule));
    }
}
