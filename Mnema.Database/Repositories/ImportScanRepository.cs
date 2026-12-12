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

public class ImportScanRepository(MnemaDataContext ctx, IMapper mapper) : AbstractNavigationalEntityRepository<ImportScan, ImportScanDto, ImportScanIncludes>(ctx, mapper),
    IImportScanRepository
{
    protected override IQueryable<ImportScan> EntityWithIncludes(IQueryable<ImportScan> query, ImportScanIncludes flags)
    {
        if (flags.HasFlag(ImportScanIncludes.Results))
        {
            query = query.Include(s => s.Results);
        }

        if (flags.HasFlag(ImportScanIncludes.ImportErrors))
        {
            query = query.Include(s => s.ImportErrors);
        }

        return query;
    }

    public Task<PagedList<ImportScanShallowDto>> GetShallowScansPaged(PaginationParams paginationParams, CancellationToken cancellationToken)
    {
        return Ctx.ImportScans
            .ProjectTo<ImportScanShallowDto>(Mapper.ConfigurationProvider)
            .OrderByDescending(x => x.CreatedUtc)
            .AsPagedList(paginationParams, cancellationToken);
    }

    public Task<ImportScanShallowDto?> GetShallowScan(Guid id, CancellationToken cancellationToken)
    {
        return Ctx.ImportScans
            .Where(s => s.Id == id)
            .ProjectTo<ImportScanShallowDto>(Mapper.ConfigurationProvider)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public Task<PagedList<ImportScanResultDto>> GetResultsPaged(Guid scanId, ImportResultStatus? status, ImportMatchConfidence? matchConfidence, string? search, PaginationParams paginationParams, CancellationToken cancellationToken)
    {
        var query = Ctx.ImportScanResults.Where(d => d.ImportScanId == scanId);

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
            .ProjectTo<ImportScanResultDto>(Mapper.ConfigurationProvider)
            .OrderBy(x => x.Status)
            .ThenBy(x => x.LastModifiedUtc)
            .ThenBy(x => x.Id)
            .AsPagedList(paginationParams, cancellationToken);
    }

    public Task<PagedList<ImportErrorDto>> GetImportErrorsPaged(Guid scanId, PaginationParams paginationParams, CancellationToken cancellationToken)
    {
        return Ctx.ImportErrors
            .Where(e => e.ImportScanId == scanId)
            .ProjectTo<ImportErrorDto>(Mapper.ConfigurationProvider)
            .OrderByDescending(x => x.CreatedUtc)
            .AsPagedList(paginationParams, cancellationToken);
    }

    public Task<bool> HasNonFinishedScan(string root, CancellationToken cancellationToken)
    {
        return Ctx.ImportScans
            .Where(s => s.Source == ImportScanSource.Directory && s.RootDir == root && s.Status != ImportScanStatus.Finished)
            .AnyAsync(cancellationToken);
    }

    public Task<bool> HasNonFinishedScan(Guid integrationId, CancellationToken cancellationToken)
    {
        // Don't block on old scans (may be bugged?)
        var staleBefore = DateTime.UtcNow.AddHours(-12);

        return Ctx.ImportScans
            .Where(s => s.Source == ImportScanSource.Integration && s.IntegrationId == integrationId && s.Status == ImportScanStatus.Started
                        && s.StartedUtc > staleBefore)
            .AnyAsync(cancellationToken);
    }

    public Task<HashSet<string>> GetAlreadyLinkedDirectoriesForRoot(string root, CancellationToken cancellationToken)
    {
        return Ctx.ImportScanResults
            .Where(d => d.ImportScan.Source == ImportScanSource.Directory && d.ImportScan.RootDir == root)
            .Where(d => d.MonitoredSeriesId != null)
            .Select(d => d.ExternalId)
            .ToHashSetAsync(cancellationToken);
    }

    public Task<List<Guid>> GetResultIds(Guid scanId, ImportResultStatus status, ImportMatchConfidence matchConfidence, CancellationToken cancellationToken)
    {
        return Ctx.ImportScanResults
            .Where(d => d.ImportScanId == scanId && d.Status == status && d.MatchConfidence == matchConfidence)
            .OrderBy(d => d.LastModifiedUtc)
            .ThenBy(d => d.Id)
            .Select(d => d.Id)
            .ToListAsync(cancellationToken);
    }

    public Task<ImportScanResult?> GetImportScanResult(Guid id, CancellationToken cancellationToken)
    {
        return Ctx.ImportScanResults.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
    }

    public Task<int> RejectResults(IEnumerable<Guid> ids, CancellationToken cancellationToken)
    {
        var idList = ids.ToList();
        var now = DateTime.UtcNow;

        return Ctx.ImportScanResults
            .Where(r => idList.Contains(r.Id) && r.Status != ImportResultStatus.Imported && r.Status != ImportResultStatus.Skipped)
            .ExecuteUpdateAsync(s => s
                .SetProperty(r => r.Status, ImportResultStatus.Rejected)
                .SetProperty(r => r.LastModifiedUtc, now), cancellationToken);
    }

    public Task<int> SkipResults(IEnumerable<Guid> ids, CancellationToken cancellationToken)
    {
        var idList = ids.ToList();
        var now = DateTime.UtcNow;

        return Ctx.ImportScanResults
            .Where(r => idList.Contains(r.Id) && r.Status != ImportResultStatus.Imported && r.Status != ImportResultStatus.Skipped)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.LastModifiedUtc, now), cancellationToken);
    }

    public Task<List<ImportScanResult>> GetImportScanResults(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
    {
        return Ctx.ImportScanResults
            .Where(x => ids.Contains(x.Id))
            .ToListAsync(cancellationToken);
    }

    public Task<ImportError?> GetImportError(Guid id, CancellationToken cancellationToken)
    {
        return Ctx.ImportErrors.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
    }

    public Task MarkFailed(Guid id, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;

        return Ctx.ImportScans.Where(s => s.Id == id)
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.Status, ImportScanStatus.Failed)
                .SetProperty(x => x.FinishedUtc, now), cancellationToken);
    }

    public Task<int> FailUnfinishedScans(CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;

        return Ctx.ImportScans
            .Where(s => s.Status == ImportScanStatus.Started || s.Status == ImportScanStatus.Queued)
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.Status, ImportScanStatus.Failed)
                .SetProperty(x => x.FinishedUtc, now), cancellationToken);
    }

    public Task DeleteError(Guid id, CancellationToken cancellationToken)
    {
        return Ctx.ImportErrors.Where(x => x.Id == id).ExecuteDeleteAsync(cancellationToken);
    }
}
