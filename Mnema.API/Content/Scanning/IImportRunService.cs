using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Hangfire;
using Mnema.API.Scheduling;
using Mnema.Common;
using Mnema.Models.DTOs.UI;
using Mnema.Models.Entities.Content;

namespace Mnema.API.Content.Scanning;

public interface IImportRunService
{
    Task<List<IntegrationType>> GetImportableIntegrations(CancellationToken cancellationToken);
    Task<FormDefinition> GetImportForm(IntegrationType type, CancellationToken cancellationToken);

    Task StartIntegrationImport(IntegrationType type, MetadataBag metadata, CancellationToken cancellationToken);

    [Queue(HangfireQueue.ImportRunQueue)]
    [DisableConcurrentExecution(timeoutInSeconds: 60 * 60)]
    Task RunIntegrationImport(IntegrationType type, MetadataBag metadata, CancellationToken cancellationToken);
}
