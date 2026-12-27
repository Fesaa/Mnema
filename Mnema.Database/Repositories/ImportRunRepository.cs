using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AutoMapper;
using AutoMapper.QueryableExtensions;
using Microsoft.EntityFrameworkCore;
using Mnema.API.Content.Scanning;
using Mnema.Common;
using Mnema.Database.Extensions;
using Mnema.Models.DTOs.Scanner;
using Mnema.Models.Entities.Scanner;
using Mnema.Models.Enums;

namespace Mnema.Database.Repositories;

public class ImportRunRepository(MnemaDataContext ctx, IMapper mapper) : AbstractNavigationalEntityRepository<ImportRun, ImportRunDto, ImportRunIncludes>(ctx, mapper),
    IImportRunRepository
{
    protected override IQueryable<ImportRun> EntityWithIncludes(IQueryable<ImportRun> query, ImportRunIncludes flags)
    {
        if (flags.HasFlag(ImportRunIncludes.Results))
        {
            query = query.Include(s => s.Results);
        }

        if (flags.HasFlag(ImportRunIncludes.ImportRunErrors))
        {
            query = query.Include(s => s.ImportRunErrors);
        }

        return query;
    }

    public Task<PagedList<ImportRunShallowDto>> GetShallowScansPaged(PaginationParams paginationParams, CancellationToken cancellationToken)
    {
        return Ctx.ImportRuns
            .ProjectTo<ImportRunShallowDto>(Mapper.ConfigurationProvider)
            .OrderByDescending(x => x.CreatedUtc)
            .ThenBy(x => x.Id)
            .AsPagedList(paginationParams, cancellationToken);
    }

    public Task<ImportRunShallowDto?> GetShallowScan(Guid id, CancellationToken cancellationToken)
    {
        return Ctx.ImportRuns
            .Where(s => s.Id == id)
            .ProjectTo<ImportRunShallowDto>(Mapper.ConfigurationProvider)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public Task<PagedList<ImportCandidateDto>> GetResultsPaged(Guid scanId, ImportCandidateStatus? status, ImportMatchConfidence? matchConfidence, string? search, PaginationParams paginationParams, CancellationToken cancellationToken)
    {
        var query = Ctx.ImportCandidates.Where(d => d.ImportRunId == scanId);

        if (status != null)
        {
            query = query.Where(d => d.Status == status);
        }

        if (matchConfidence != null)
        {
            query = query.Where(d => d.MatchConfidence == matchConfidence);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(d => d.ParsedSeriesName.ToLower().Contains(term) || d.ExternalId.ToLower().Contains(term));
        }

        return query
            .ProjectTo<ImportCandidateDto>(Mapper.ConfigurationProvider)
            .OrderBy(x => x.Status)
            .ThenBy(x => x.CreatedUtc)
            .ThenBy(x => x.Id)
            .AsPagedList(paginationParams, cancellationToken);
    }

    public Task<PagedList<ImportRunErrorDto>> GetImportRunErrorsPaged(Guid scanId, PaginationParams paginationParams, CancellationToken cancellationToken)
    {
        return Ctx.ImportRunErrors
            .Where(e => e.ImportRunId == scanId)
            .ProjectTo<ImportRunErrorDto>(Mapper.ConfigurationProvider)
            .OrderByDescending(x => x.CreatedUtc)
            .ThenBy(x => x.Id)
            .AsPagedList(paginationParams, cancellationToken);
    }

    public Task<bool> HasNonFinishedScan(string root, CancellationToken cancellationToken)
    {
        // Don't block on old scans (may be bugged?)
        var staleBefore = DateTime.UtcNow.AddHours(-12);

        return Ctx.ImportRuns
            .Where(s => s.Source == ImportSource.Directory && s.RootDir == root
                        && (s.Status == ImportRunStatus.Started || s.Status == ImportRunStatus.Queued)
                        && s.StartedUtc > staleBefore)
            .AnyAsync(cancellationToken);
    }

    public Task<bool> HasNonFinishedScan(Guid integrationId, CancellationToken cancellationToken)
    {
        // Don't block on old scans (may be bugged?)
        var staleBefore = DateTime.UtcNow.AddHours(-12);

        return Ctx.ImportRuns
            .Where(s => s.Source == ImportSource.Integration && s.IntegrationId == integrationId && s.Status == ImportRunStatus.Started
                        && s.StartedUtc > staleBefore)
            .AnyAsync(cancellationToken);
    }

    public Task<HashSet<string>> GetAlreadyLinkedDirectoriesForRoot(string root, CancellationToken cancellationToken)
    {
        return Ctx.ImportCandidates
            .Where(d => d.ImportRun.Source == ImportSource.Directory && d.ImportRun.RootDir == root)
            .Where(d => d.MonitoredSeriesId != null)
            .Select(d => d.ExternalId)
            .ToHashSetAsync(cancellationToken);
    }

    public Task<List<Guid>> GetResultIds(Guid scanId, ImportCandidateStatus status, ImportMatchConfidence matchConfidence, CancellationToken cancellationToken)
    {
        return Ctx.ImportCandidates
            .Where(d => d.ImportRunId == scanId && d.Status == status && d.MatchConfidence == matchConfidence)
            .OrderBy(d => d.CreatedUtc)
            .ThenBy(d => d.Id)
            .Select(d => d.Id)
            .ToListAsync(cancellationToken);
    }

    public Task<ImportCandidate?> GetImportCandidate(Guid id, CancellationToken cancellationToken)
    {
        return Ctx.ImportCandidates.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
    }

    private const int IdChunkSize = 500;

    public async Task<int> RejectResults(IEnumerable<Guid> ids, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        var rejected = 0;

        foreach (var idList in ids.Chunk(IdChunkSize))
        {
            rejected += await Ctx.ImportCandidates
                .Where(r => idList.Contains(r.Id) && r.Status != ImportCandidateStatus.Imported && r.Status != ImportCandidateStatus.Skipped)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(r => r.Status, ImportCandidateStatus.Rejected)
                    .SetProperty(r => r.FailureReason, (ImportFailureReason?)null)
                    .SetProperty(r => r.LastModifiedUtc, now), cancellationToken);
        }

        return rejected;
    }

    public async Task<List<ImportCandidate>> GetImportCandidates(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
    {
        var candidates = new List<ImportCandidate>(ids.Count);

        foreach (var chunk in ids.Chunk(IdChunkSize))
        {
            candidates.AddRange(await Ctx.ImportCandidates
                .Where(x => chunk.Contains(x.Id))
                .ToListAsync(cancellationToken));
        }

        return candidates;
    }

    public Task<ImportRunError?> GetImportRunError(Guid id, CancellationToken cancellationToken)
    {
        return Ctx.ImportRunErrors.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
    }

    public Task MarkFailed(Guid id, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;

        return Ctx.ImportRuns.Where(s => s.Id == id)
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.Status, ImportRunStatus.Failed)
                .SetProperty(x => x.FinishedUtc, now), cancellationToken);
    }

    public Task<int> FailUnfinishedScans(CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;

        return Ctx.ImportRuns
            .Where(s => s.Status == ImportRunStatus.Started || s.Status == ImportRunStatus.Queued)
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.Status, ImportRunStatus.Failed)
                .SetProperty(x => x.FinishedUtc, now), cancellationToken);
    }

    public Task DeleteError(Guid id, CancellationToken cancellationToken)
    {
        return Ctx.ImportRunErrors.Where(x => x.Id == id).ExecuteDeleteAsync(cancellationToken);
    }
}
