using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AutoMapper;
using AutoMapper.QueryableExtensions;
using Microsoft.EntityFrameworkCore;
using Mnema.API.Monitoring;
using Mnema.Common;
using Mnema.Common.Extensions;
using Mnema.Database.Extensions;
using Mnema.Models.DTOs.Content;
using Mnema.Models.Entities.Content;
using Mnema.Models.Enums;
using Mnema.Models.Publication;

namespace Mnema.Database.Repositories;

public class MonitoredSeriesRepository(MnemaDataContext ctx, IMapper mapper)
    : AbstractNavigationalEntityRepository<MonitoredSeries, MonitoredSeriesDto, MonitoredSeriesIncludes>(ctx, mapper), IMonitoredSeriesRepository
{
    public Task<List<MonitoredSeriesSlimDto>> GetAllSlimUntrackedAsync(CancellationToken cancellationToken = default)
    {
        return Ctx.MonitoredSeries
            .AsNoTracking()
            .ProjectTo<MonitoredSeriesSlimDto>(Mapper.ConfigurationProvider)
            .ToListAsync(cancellationToken);
    }

    public Task<MonitoredSeriesSlimDto?> GetSlimById(Guid id, CancellationToken cancellationToken = default)
    {
        return Ctx.MonitoredSeries
            .AsNoTracking()
            .Where(s => s.Id == id)
            .ProjectTo<MonitoredSeriesSlimDto>(Mapper.ConfigurationProvider)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public Task<PagedList<MonitoredSeriesListItemDto>> GetMonitoredSeriesDtosForUser(
        MonitoredSeriesSearchQueryDto searchQueryDto, PaginationParams pagination,
        CancellationToken cancellationToken)
    {
        var terms = NormalizedQueryTerms(searchQueryDto.Query);

        var query = WhereTitleMatches(Ctx.MonitoredSeries, terms)
            .WhereIf(searchQueryDto.Provider.HasValue, m => m.Provider == searchQueryDto.Provider)
            .WhereIf(searchQueryDto.Format.HasValue, m => m.Format == searchQueryDto.Format);

        if (searchQueryDto.PublicationStatus is {} publicationStatus)
        {
            if (publicationStatus is PublicationStatus.Ongoing)
            {
                query = query.Where(m => m.PublicationStatus == PublicationStatus.Ongoing);
            }
            else
            {
                query = query.Where(m => m.PublicationStatus != PublicationStatus.Ongoing &&  m.PublicationStatus != PublicationStatus.Unknown);
            }
        }

        return query
            .ProjectTo<MonitoredSeriesListItemDto>(Mapper.ConfigurationProvider)
            .OrderBy(m => m.NormalizedTitle)
            .ThenBy(m => m.Id)
            .AsPagedList(pagination, cancellationToken);
    }

    public Task<List<MonitoredSeriesLookupDto>> LookupMonitoredSeries(string query, int limit,
        CancellationToken cancellationToken)
    {
        var terms = NormalizedQueryTerms(query);
        if (terms.Count == 0) return Task.FromResult(new List<MonitoredSeriesLookupDto>());

        return WhereTitleMatches(Ctx.MonitoredSeries, terms)
            .OrderBy(m => m.NormalizedTitle)
            .Take(Math.Clamp(limit, 1, 20))
            .ProjectTo<MonitoredSeriesLookupDto>(Mapper.ConfigurationProvider)
            .ToListAsync(cancellationToken);
    }

    private static List<string> NormalizedQueryTerms(string query)
    {
        return (query ?? string.Empty)
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(term => term.ToNormalized())
            .Where(term => !string.IsNullOrEmpty(term))
            .Distinct()
            .ToList();
    }

    private static IQueryable<MonitoredSeries> WhereTitleMatches(IQueryable<MonitoredSeries> series,
        List<string> terms)
    {
        foreach (var term in terms)
        {
            series = series.Where(m => m.NormalizedTitle.Contains(term));
        }

        return series;
    }

    public Task<bool> AnyWithoutExternalIdAsync(CancellationToken cancellationToken = default)
    {
        return Ctx.MonitoredSeries
            .AnyAsync(s => s.ExternalId == null || s.ExternalId == string.Empty, cancellationToken);
    }

    public Task<List<Provider>> GetProviders(CancellationToken cancellationToken = default)
    {
        return Ctx.MonitoredSeries
            .Select(s => s.Provider)
            .Distinct()
            .ToListAsync(cancellationToken);
    }

    public Task<List<SeriesRefreshInfo>> GetSeriesEligibleForRefresh(CancellationToken cancellationToken = default)
    {
        var cutoffDate = DateTime.UtcNow.AddDays(-7);

        return Ctx.MonitoredSeries
            .Where(s => s.LastDataRefreshUtc < cutoffDate)
            .Where(s => !string.IsNullOrEmpty(s.HardcoverId) || !string.IsNullOrEmpty(s.MangaBakaId)
                        // Locked chapters, and their prices, are only updated by a refresh
                        || (s.Provider == Provider.TappyToon && !string.IsNullOrEmpty(s.ExternalId)))
            .Select(s => new SeriesRefreshInfo(s.Id, s.Title, s.Provider))
            .ToListAsync(cancellationToken);
    }

    public async Task<Dictionary<string, List<Guid>>> GetIdsByHardcoverIds(List<string> ids, CancellationToken cancellationToken = default)
    {
        return await Ctx.MonitoredSeries
            .Where(s => ids.Contains(s.HardcoverId))
            .Select(s => new { s.Id, s.HardcoverId })
            .GroupBy(s => s.HardcoverId)
            .ToDictionaryAsync(g => g.Key, g => g.Select(s => s.Id).ToList(), cancellationToken);
    }

    public async Task<Dictionary<string, List<Guid>>> GetIdsByMangaBakaIds(List<string> ids, CancellationToken cancellationToken = default)
    {
        return await Ctx.MonitoredSeries
            .Where(s => ids.Contains(s.MangaBakaId))
            .Select(s => new { s.Id, s.MangaBakaId })
            .GroupBy(s => s.MangaBakaId)
            .ToDictionaryAsync(g => g.Key, g => g.Select(s => s.Id).ToList(), cancellationToken);
    }

    public async Task<Dictionary<string, List<Guid>>> GetIdsByExternalIds(List<string> ids, Provider provider, CancellationToken cancellationToken = default)
    {
        return await Ctx.MonitoredSeries
            .Where(s => ids.Contains(s.ExternalId) && s.Provider == provider)
            .Select(s => new { s.Id, s.ExternalId })
            .GroupBy(s => s.ExternalId)
            .ToDictionaryAsync(g => g.Key, g => g.Select(s => s.Id).ToList(), cancellationToken);
    }

    public Task<MonitoredChapter?> GetChapter(Guid seriesId, Guid chapterId, CancellationToken cancellationToken = default)
    {
        return Ctx.MonitoredChapters
            .FirstOrDefaultAsync(c => c.Id == chapterId && c.SeriesId == seriesId, cancellationToken);
    }

    public async Task<ExternalIdLookup> GetExternalIdLookup(CancellationToken cancellationToken = default)
    {
        var rows = await Ctx.MonitoredSeries
            .Where(m => m.MangaBakaId != string.Empty || m.HardcoverId != string.Empty)
            .Select(m => new { m.Id, m.Format, m.MangaBakaId, m.HardcoverId, m.SearchTitles })
            .ToListAsync(cancellationToken);

        var lookup = new ExternalIdLookup([], [], []);
        foreach (var row in rows)
        {
            if (int.TryParse(row.MangaBakaId, out var mangaBakaId) && mangaBakaId > 0)
                lookup.MangaBaka.TryAdd(mangaBakaId, row.Id);

            if (int.TryParse(row.HardcoverId, out var hardcoverId) && hardcoverId > 0)
                lookup.Hardcover.TryAdd(hardcoverId, row.Id);

            foreach (var title in row.SearchTitles)
            {
                lookup.ByTitle.TryAdd((row.Format, title.NormalizedTitle), row.Id);
            }
        }

        return lookup;
    }

    public Task<MonitoredSeries?> GetByMetadataIds(string hardcoverId, string mangaBakaId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(hardcoverId) && string.IsNullOrEmpty(mangaBakaId))
            return Task.FromResult<MonitoredSeries?>(null);

        return Ctx.MonitoredSeries
            .Where(m => (!string.IsNullOrEmpty(hardcoverId) && m.HardcoverId == hardcoverId)
                        || (!string.IsNullOrEmpty(mangaBakaId) && m.MangaBakaId == mangaBakaId))
            .FirstOrDefaultAsync(cancellationToken);
    }

    public Task<List<MonitoredSeries>> GetByProvider(Provider provider, CancellationToken cancellationToken = default)
    {
        return Ctx.MonitoredSeries
            .Where(s => s.Provider == provider)
            .ToListAsync(cancellationToken);
    }

    public async Task<List<ScheduledSeries>> GetScheduledSeries(Provider provider, CancellationToken cancellationToken = default)
    {
        var series = await Ctx.MonitoredSeries
            .AsNoTracking()
            .Where(s => s.Provider == provider)
            .Select(s => new ScheduledSeries(s.Id, s.Title, s.ExternalId, s.CoverUrl, s.Metadata))
            .ToListAsync(cancellationToken);

        return series
            .Where(s => !s.Metadata.GetKey(RequestConstants.DisableScheduledDownloading))
            .ToList();
    }

    public async Task<List<string>> GetScheduledExternalIds(Provider provider, CancellationToken cancellationToken = default)
    {
        return (await GetScheduledSeries(provider, cancellationToken))
            .Select(s => s.ExternalId)
            .ToList();
    }

    public Task<MonitoredSeries?> GetByTitle(string title, Provider provider, CancellationToken cancellationToken = default)
    {
        var normalizedTitle = title.ToNormalized();

        return Ctx.MonitoredSeries
            .Where(s => s.Provider == provider && s.NormalizedTitle == normalizedTitle)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public Task<List<MonitoredChapter>> GetUpcomingChapters(CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow.Date;
        var daysSinceMonday = ((int)now.DayOfWeek + 6) % 7;
        var startOfWeek = now.AddDays(-daysSinceMonday);

        return Ctx.MonitoredChapters
            .Where(c => c.Status == MonitoredChapterStatus.Upcoming
                        || (c.Status == MonitoredChapterStatus.Missing && c.ReleaseDate >= startOfWeek))
            .Where(c => string.IsNullOrEmpty(c.Series.ExternalId))
            .Include(c => c.Series)
            .ToListAsync(cancellationToken);
    }

    public Task<PagedList<MonitoredChapterDto>> GetMissingChapters(PaginationParams pagination,
        CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;

        return Ctx.MonitoredChapters
            .Where(c => c.Status == MonitoredChapterStatus.Missing ||
                        // We do the extra check for upcoming chapters, as the status isn't real time
                        // But rather only updated when the metadata is (I.e. with the hangfire task)
                        (c.Status == MonitoredChapterStatus.Upcoming && c.ReleaseDate < now))
            .Where(c => string.IsNullOrEmpty(c.Series.ExternalId))
            .ProjectTo<MonitoredChapterDto>(Mapper.ConfigurationProvider)
            .OrderBy(c => c.ReleaseDate)
            .ThenBy(c => c.Title)
            .ThenBy(c => c.Id)
            .AsPagedList(pagination, cancellationToken);
    }

    public Task<bool> CheckDuplicateSeries(Guid? current, CreateOrUpdateMonitoredSeriesDto dto,
        CancellationToken cancellationToken = default)
    {
        if (!string.IsNullOrEmpty(dto.ExternalId))
        {
            return Ctx.MonitoredSeries
                .Where(s => current == null || s.Id != current)
                .Where(s => s.ExternalId == dto.ExternalId)
                .AnyAsync(cancellationToken);
        }

        var normalizedTitles = dto.ValidTitles.Select(t => t.ToNormalized()).ToList();

        return Ctx.MonitoredSeries
            .Where(s => current == null || s.Id != current)
            .Where(s => s.Format == dto.Format && Ctx.SearchTitles
                .Where(t => t.MonitoredSeriesId == s.Id)
                .Any(t => normalizedTitles.Contains(t.NormalizedTitle)))
            .AnyAsync(cancellationToken);
    }

    private const int QueryChunkSize = 500;

    public async Task<HashSet<string>> GetMonitoredExternalIds(IEnumerable<string> externalIds, CancellationToken cancellationToken = default)
    {
        var found = new HashSet<string>();

        foreach (var chunk in externalIds.Chunk(QueryChunkSize))
        {
            found.UnionWith(await Ctx.MonitoredSeries
                .Where(s => chunk.Contains(s.ExternalId))
                .Select(s => s.ExternalId)
                .ToListAsync(cancellationToken));
        }

        return found;
    }

    public async Task<HashSet<(Format Format, string NormalizedTitle)>> GetMonitoredTitles(IEnumerable<string> normalizedTitles, CancellationToken cancellationToken = default)
    {
        var titles = new HashSet<(Format Format, string NormalizedTitle)>();

        foreach (var chunk in normalizedTitles.Chunk(QueryChunkSize))
        {
            var found = await Ctx.SearchTitles
                .Where(t => chunk.Contains(t.NormalizedTitle))
                .Join(Ctx.MonitoredSeries, t => t.MonitoredSeriesId, s => s.Id, (t, s) => new { s.Format, t.NormalizedTitle })
                .Distinct()
                .ToListAsync(cancellationToken);

            titles.UnionWith(found.Select(t => (t.Format, t.NormalizedTitle)));
        }

        return titles;
    }

    public void RemoveRange(IEnumerable<MonitoredChapter> chapters)
    {
        Ctx.MonitoredChapters.RemoveRange(chapters);
    }

    protected override IQueryable<MonitoredSeries> EntityWithIncludes(IQueryable<MonitoredSeries> query, MonitoredSeriesIncludes flags)
    {
        return query.Includes(flags);
    }
}
