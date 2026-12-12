using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Mnema.API.Data;
using Mnema.Common;
using Mnema.Models.DTOs.Scanner;
using Mnema.Models.Entities.Scanner;
using Mnema.Models.Enums;

namespace Mnema.API.Content.Scanning;

public interface IImportScanRepository : INavigationalEntityRepository<ImportScan, ImportScanDto, ImportScanIncludes>
{
    Task<PagedList<ImportScanShallowDto>> GetShallowScansPaged(PaginationParams paginationParams, CancellationToken cancellationToken);

    Task<ImportScanShallowDto?> GetShallowScan(Guid id, CancellationToken cancellationToken);

    Task<PagedList<ImportScanResultDto>> GetResultsPaged(Guid scanId, ImportResultStatus? status, ImportMatchConfidence? matchConfidence, string? search, PaginationParams paginationParams, CancellationToken cancellationToken);
    Task<PagedList<ImportErrorDto>> GetImportErrorsPaged(Guid scanId, PaginationParams paginationParams, CancellationToken cancellationToken);

    Task<bool> HasNonFinishedScan(string root, CancellationToken cancellationToken);
    Task<bool> HasNonFinishedScan(Guid integrationId, CancellationToken cancellationToken);

    Task<HashSet<string>> GetAlreadyLinkedDirectoriesForRoot(string root, CancellationToken cancellationToken);

    Task<List<Guid>> GetResultIds(Guid scanId, ImportResultStatus status, ImportMatchConfidence matchConfidence, CancellationToken cancellationToken);
    Task<ImportScanResult?> GetImportScanResult(Guid id, CancellationToken cancellationToken);
    Task<List<ImportScanResult>> GetImportScanResults(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);
    Task<int> RejectResults(IEnumerable<Guid> ids, CancellationToken cancellationToken);

    Task<int> SkipResults(IEnumerable<Guid> ids, CancellationToken cancellationToken);
    Task<ImportError?> GetImportError(Guid id, CancellationToken cancellationToken);
    Task DeleteError(Guid id, CancellationToken cancellationToken);
    Task MarkFailed(Guid id, CancellationToken cancellationToken);

    Task<int> FailUnfinishedScans(CancellationToken cancellationToken);

}

[Flags]
public enum ImportScanIncludes
{
    None = 0,
    Results = 1 << 0,
    ImportErrors = 1 << 1,
}
