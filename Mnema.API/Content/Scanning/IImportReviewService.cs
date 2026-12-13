using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Mnema.Models.DTOs.Content;
using Mnema.Models.DTOs.Scanner;
using Mnema.Models.Entities.Content;

namespace Mnema.API.Content.Scanning;

public interface IImportReviewService
{
    Task<BulkImportOutcomeDto> AutoAcceptExactImports(Guid scanId, CancellationToken cancellationToken);

    Task RejectImport(Guid id, CancellationToken cancellationToken);
    Task RestoreImport(Guid id, CancellationToken cancellationToken);
    Task UpdateImport(Guid id, UpdateImportCandidateDto dto, CancellationToken cancellationToken);
    Task<ImportOutcome> AutoAcceptImport(Guid id, CancellationToken cancellationToken);
    Task<ImportOutcome> AcceptImport(Guid id, CreateOrUpdateMonitoredSeriesDto dto, CancellationToken cancellationToken);

    Task<BulkImportOutcomeDto> RejectImports(IEnumerable<Guid> ids, CancellationToken cancellationToken);
    Task<BulkImportOutcomeDto> AutoAcceptImports(IEnumerable<Guid> ids, CancellationToken cancellationToken);
}
