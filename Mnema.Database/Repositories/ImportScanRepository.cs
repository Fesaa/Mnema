using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AutoMapper;
using AutoMapper.QueryableExtensions;
using Microsoft.EntityFrameworkCore;
using Mnema.API.Repositories;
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
        if (flags.HasFlag(ImportScanIncludes.DirectoryImports))
        {
            query = query.Include(s => s.DirectoryImportResults);
        }

        if (flags.HasFlag(ImportScanIncludes.ImportErrors))
        {
            query = query.Include(s => s.ImportErrors);
        }

        return query;
    }

    public Task<PagedList<ImportScanShallowDto>> GetShallowScansPaged(PaginationParams paginationParams, CancellationToken cancellationToken)
    {
        return ctx.ImportScans
            .ProjectTo<ImportScanShallowDto>(mapper.ConfigurationProvider)
            .OrderByDescending(x => x.CreatedUtc)
            .AsPagedList(paginationParams, cancellationToken);
    }

    public Task<ImportScanShallowDto?> GetShallowScan(Guid id, CancellationToken cancellationToken)
    {
        return ctx.ImportScans
            .Where(s => s.Id == id)
            .ProjectTo<ImportScanShallowDto>(mapper.ConfigurationProvider)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public Task<PagedList<DirectoryImportResultDto>> GetDirectoryImportsPaged(Guid scanId, DirectoryImportStatus? status, string? search, PaginationParams paginationParams, CancellationToken cancellationToken)
    {
        var query = ctx.DirectoryImportResults.Where(d => d.ImportScanId == scanId);

        if (status != null)
        {
            query = query.Where(d => d.Status == status);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(d => d.ParsedSeriesName.ToLower().Contains(term) || d.Directory.ToLower().Contains(term));
        }

        return query
            .ProjectTo<DirectoryImportResultDto>(mapper.ConfigurationProvider)
            .OrderBy(x => x.Status)
            .ThenBy(x => x.QueuePosition)
            .AsPagedList(paginationParams, cancellationToken);
    }

    public Task<PagedList<ImportErrorDto>> GetImportErrorsPaged(Guid scanId, PaginationParams paginationParams, CancellationToken cancellationToken)
    {
        return ctx.ImportErrors
            .Where(e => e.ImportScanId == scanId)
            .ProjectTo<ImportErrorDto>(mapper.ConfigurationProvider)
            .OrderByDescending(x => x.CreatedUtc)
            .AsPagedList(paginationParams, cancellationToken);
    }

    public Task<bool> HasNonFinishedScan(string root, CancellationToken cancellationToken)
    {
        return ctx.ImportScans
            .Where(s => s.RootDir == root && s.Status != ImportScanStatus.Finished)
            .AnyAsync(cancellationToken);
    }

    public Task<HashSet<string>> GetAlreadyLinkedDirectoriesForRoot(string root, CancellationToken cancellationToken)
    {
        return ctx.DirectoryImportResults
            .Where(d => d.ImportScan.RootDir == root)
            .Where(d => d.MonitoredSeriesId != null)
            .Select(d => d.Directory)
            .ToHashSetAsync(cancellationToken);
    }

    public async Task<int> GetMaxQueuePosition(Guid scanId, DirectoryImportStatus status,  CancellationToken cancellationToken)
    {
        return await ctx.DirectoryImportResults
            .Where(d => d.ImportScanId == scanId && d.Status == status)
            .Select(d => (int?) d.QueuePosition)
            .MaxAsync(cancellationToken) ?? 0;
    }

    public Task<DirectoryImportResult?> GetDirectoryImportResult(Guid id, CancellationToken cancellationToken)
    {
        return ctx.DirectoryImportResults.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
    }

    public Task<ImportError?> GetImportError(Guid id, CancellationToken cancellationToken)
    {
        return ctx.ImportErrors.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
    }

    public Task DeleteError(Guid id, CancellationToken cancellationToken)
    {
        return ctx.ImportErrors.Where(x => x.Id == id).ExecuteDeleteAsync(cancellationToken);
    }
}
