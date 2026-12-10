using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Hangfire;
using Mnema.API.Scheduling;
using Mnema.Common;
using Mnema.Models.DTOs.Content;
using Mnema.Models.DTOs.Scanner;
using Mnema.Models.DTOs.UI;
using Mnema.Models.Entities.Content;

namespace Mnema.API.Content.Scanning;

public interface IImportScanService
{
    /// <summary>
    /// Integrations that are configured, and can be imported from
    /// </summary>
    Task<List<IntegrationType>> GetImportableIntegrations(CancellationToken cancellationToken);

    Task<FormDefinition> GetImportForm(IntegrationType type, CancellationToken cancellationToken);

    /// <summary>
    /// Checks the values, then reads the integration in the background
    /// </summary>
    Task StartIntegrationImport(IntegrationType type, MetadataBag metadata, CancellationToken cancellationToken);

    [Queue(HangfireQueue.ImportScanQueue)]
    [DisableConcurrentExecution(timeoutInSeconds: 60 * 60)]
    Task RunIntegrationImport(IntegrationType type, MetadataBag metadata, CancellationToken cancellationToken);

    /// <summary>
    /// Imports every result that is waiting and has ids from the source itself
    /// </summary>
    Task<ImportAllResultDto> AutoAcceptExactImports(Guid scanId, CancellationToken cancellationToken);

    Task RejectImport(Guid id, CancellationToken cancellationToken);
    Task SkipImport(Guid id, CancellationToken cancellationToken);
    Task RestoreImport(Guid id, CancellationToken cancellationToken);
    Task UpdateImport(Guid id, UpdateImportScanResultDto dto, CancellationToken cancellationToken);
    Task AutoAcceptImport(Guid id, CancellationToken cancellationToken);
    Task AcceptImport(Guid id, CreateOrUpdateMonitoredSeriesDto dto, CancellationToken cancellationToken);
}
