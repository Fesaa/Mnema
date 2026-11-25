using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AutoMapper;
using Microsoft.EntityFrameworkCore;
using Mnema.API;
using Mnema.Models.DTOs.Content;
using Mnema.Models.Entities.Content;
using Mnema.Models.Enums;

namespace Mnema.Database.Repositories;

public class ReleaseDecisionRepository(MnemaDataContext ctx, IMapper mapper)
    : AbstractEntityEntityRepository<ReleaseDecision, ReleaseDecisionDto>(ctx, mapper), IReleaseDecisionRepository
{
    public Task<List<ReleaseDecision>> GetForRelease(Provider provider, string releaseId, CancellationToken ct = default)
    {
        return ctx.ReleaseDecisions
            .Where(d => d.Provider == provider && d.ReleaseId == releaseId)
            .OrderByDescending(d => d.CreatedUtc)
            .ToListAsync(ct);
    }
}
