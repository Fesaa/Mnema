using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AutoMapper;
using Microsoft.EntityFrameworkCore;
using Mnema.API.Connections;
using Mnema.Models.DTOs.Content;
using Mnema.Models.Entities.Content;

namespace Mnema.Database.Repositories;

public class IntegrationRepository(MnemaDataContext ctx, IMapper mapper):
    AbstractEntityRepository<Integration, IntegrationDto>(ctx, mapper), IIntegrationRepository
{

    public Task<List<IntegrationType>> GetInUseTypesAsync(CancellationToken cancellationToken)
    {
        return ctx.Integrations
            .Select(c => c.Type)
            .ToListAsync(cancellationToken: cancellationToken);
    }

    public Task<Integration?> GetIntegrationAsync(IntegrationType type, CancellationToken cancellationToken)
    {
        return ctx.Integrations
            .FirstOrDefaultAsync(x => x.Type == type, cancellationToken: cancellationToken);
    }

}
