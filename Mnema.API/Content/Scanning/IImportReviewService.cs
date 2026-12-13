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
    Task<ImportAllResultDto> AutoAcceptExactImports(Guid scanId, CancellationToken cancellationToken);

    Task RejectImport(Guid id, CancellationToken cancellationToken);
    Task RestoreImport(Guid id, CancellationToken cancellationToken);
    Task UpdateImport(Guid id, UpdateImportCandidateDto dto, CancellationToken cancellationToken);
    Task AutoAcceptImport(Guid id, CancellationToken cancellationToken);
    Task AcceptImport(Guid id, CreateOrUpdateMonitoredSeriesDto dto, CancellationToken cancellationToken);

    Task<BulkImportResultDto> RejectImports(IEnumerable<Guid> ids, CancellationToken cancellationToken);
    Task<BulkImportResultDto> AutoAcceptImports(IEnumerable<Guid> ids, CancellationToken cancellationToken);
}
