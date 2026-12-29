using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Mnema.Models.DTOs.Content;
using Mnema.Models.DTOs.UI;
using Mnema.Models.Entities.Content;

namespace Mnema.API.Connections;

public interface IIntegrationService
{
    Task MarkAsFailed(Guid id, string? message, CancellationToken cancellationToken);
    Task ReleaseFailedLock(Guid id, CancellationToken cancellationToken);
    Task ReleaseExpiredLock(Guid id, CancellationToken cancellationToken);
    Task UpdateIntegrationAsync(IntegrationDto dto, CancellationToken cancellationToken);
    Task<FormDefinition?> GetFormDefinitionForType(IntegrationType type, CancellationToken cancellationToken);
    Task<List<IntegrationType>> GetFreeTypesAsync(CancellationToken cancellationToken);
}
