using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Mnema.API.Data;
using Mnema.Models.DTOs.Content;
using Mnema.Models.Entities.Content;

namespace Mnema.API.Connections;

public interface IIntegrationRepository: IEntityRepository<Integration, IntegrationDto>
{
    Task<List<IntegrationType>> GetInUseTypesAsync(CancellationToken cancellationToken);
    Task<Integration?> GetIntegrationAsync(IntegrationType type, CancellationToken cancellationToken);
}
