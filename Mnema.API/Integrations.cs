using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Mnema.Models.DTOs.Content;
using Mnema.Models.DTOs.UI;
using Mnema.Models.Entities.Content;

namespace Mnema.API;

public interface IIntegrationRepository: IEntityRepository<Integration, IntegrationDto>
{
    Task<List<IntegrationType>> GetInUseTypesAsync(CancellationToken cancellationToken);
    Task<Integration?> GetIntegrationAsync(IntegrationType type, CancellationToken cancellationToken);
}

public interface IIntegrationService
{
    Task MarkAsFailed(Guid id, CancellationToken cancellationToken);
    Task ReleaseFailedLock(Guid id, CancellationToken cancellationToken);
    Task UpdateIntegrationAsync(IntegrationDto dto, CancellationToken cancellationToken);
    Task<FormDefinition?> GetFormDefinitionForType(IntegrationType type, CancellationToken cancellationToken);
}
