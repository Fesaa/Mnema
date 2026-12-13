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

public interface IImportRunRepository : INavigationalEntityRepository<ImportRun, ImportRunDto, ImportRunIncludes>
{
    Task<PagedList<ImportRunShallowDto>> GetShallowScansPaged(PaginationParams paginationParams, CancellationToken cancellationToken);

    Task<ImportRunShallowDto?> GetShallowScan(Guid id, CancellationToken cancellationToken);

    Task<PagedList<ImportCandidateDto>> GetResultsPaged(Guid scanId, ImportCandidateStatus? status, ImportMatchConfidence? matchConfidence, string? search, PaginationParams paginationParams, CancellationToken cancellationToken);
    Task<PagedList<ImportRunErrorDto>> GetImportRunErrorsPaged(Guid scanId, PaginationParams paginationParams, CancellationToken cancellationToken);

    Task<bool> HasNonFinishedScan(string root, CancellationToken cancellationToken);
    Task<bool> HasNonFinishedScan(Guid integrationId, CancellationToken cancellationToken);

    Task<HashSet<string>> GetAlreadyLinkedDirectoriesForRoot(string root, CancellationToken cancellationToken);

    Task<List<Guid>> GetResultIds(Guid scanId, ImportCandidateStatus status, ImportMatchConfidence matchConfidence, CancellationToken cancellationToken);
    Task<ImportCandidate?> GetImportCandidate(Guid id, CancellationToken cancellationToken);
    Task<List<ImportCandidate>> GetImportCandidates(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);
    Task<int> RejectResults(IEnumerable<Guid> ids, CancellationToken cancellationToken);

    Task<ImportRunError?> GetImportRunError(Guid id, CancellationToken cancellationToken);
    Task DeleteError(Guid id, CancellationToken cancellationToken);
    Task MarkFailed(Guid id, CancellationToken cancellationToken);

    Task<int> FailUnfinishedScans(CancellationToken cancellationToken);

}

[Flags]
public enum ImportRunIncludes
{
    None = 0,
    Results = 1 << 0,
    ImportRunErrors = 1 << 1,
}
