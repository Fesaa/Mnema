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
    Task<List<IntegrationType>> GetImportableIntegrations(CancellationToken cancellationToken);
    Task<FormDefinition> GetImportForm(IntegrationType type, CancellationToken cancellationToken);

    Task StartIntegrationImport(IntegrationType type, MetadataBag metadata, CancellationToken cancellationToken);

    [Queue(HangfireQueue.ImportScanQueue)]
    [DisableConcurrentExecution(timeoutInSeconds: 60 * 60)]
    Task RunIntegrationImport(IntegrationType type, MetadataBag metadata, CancellationToken cancellationToken);

    Task<ImportAllResultDto> AutoAcceptExactImports(Guid scanId, CancellationToken cancellationToken);

    Task RejectImport(Guid id, CancellationToken cancellationToken);
    Task SkipImport(Guid id, CancellationToken cancellationToken);
    Task RestoreImport(Guid id, CancellationToken cancellationToken);
    Task UpdateImport(Guid id, UpdateImportScanResultDto dto, CancellationToken cancellationToken);
    Task AutoAcceptImport(Guid id, CancellationToken cancellationToken);
    Task AcceptImport(Guid id, CreateOrUpdateMonitoredSeriesDto dto, CancellationToken cancellationToken);

    Task<BulkImportResultDto> RejectImports(IEnumerable<Guid> ids, CancellationToken cancellationToken);
    Task<BulkImportResultDto> SkipImports(IEnumerable<Guid> ids, CancellationToken cancellationToken);
    Task<BulkImportResultDto> AutoAcceptImports(IEnumerable<Guid> ids, CancellationToken cancellationToken);
}
