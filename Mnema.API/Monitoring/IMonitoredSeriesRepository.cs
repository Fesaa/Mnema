using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Mnema.API.Data;
using Mnema.Common;
using Mnema.Models.DTOs.Content;
using Mnema.Models.Entities.Content;
using Mnema.Models.Enums;

namespace Mnema.API.Monitoring;

public interface IMonitoredSeriesRepository: INavigationalEntityRepository<MonitoredSeries, MonitoredSeriesDto, MonitoredSeriesIncludes>
{
    Task<List<MonitoredSeriesSlimDto>> GetAllSlimUntrackedAsync(CancellationToken cancellationToken = default);
    Task<MonitoredSeriesSlimDto?> GetSlimById(Guid id, CancellationToken cancellationToken = default);
    Task<PagedList<MonitoredSeriesListItemDto>> GetMonitoredSeriesDtosForUser(MonitoredSeriesSearchQueryDto searchQueryDto, PaginationParams pagination, CancellationToken cancellationToken);
    Task<List<MonitoredSeriesLookupDto>> LookupMonitoredSeries(string query, int limit, CancellationToken cancellationToken);
    Task<bool> AnyWithoutExternalIdAsync(CancellationToken cancellationToken = default);
    Task<List<Provider>> GetProviders(CancellationToken cancellationToken = default);
    Task<List<SeriesRefreshInfo>> GetSeriesEligibleForRefresh(CancellationToken cancellationToken = default);
    Task<Dictionary<string, List<Guid>>> GetIdsByHardcoverIds(List<string> ids, CancellationToken cancellationToken = default);
    Task<Dictionary<string, List<Guid>>> GetIdsByMangaBakaIds(List<string> ids, CancellationToken cancellationToken = default);
    Task<Dictionary<string, List<Guid>>> GetIdsByExternalIds(List<string> ids, Provider provider, CancellationToken cancellationToken = default);
    Task<MonitoredChapter?> GetChapter(Guid seriesId, Guid chapterId, CancellationToken cancellationToken = default);
    Task<ExternalIdLookup> GetExternalIdLookup(CancellationToken cancellationToken = default);
    Task<MonitoredSeries?> GetByMetadataIds(string hardcoverId, string mangaBakaId, CancellationToken cancellationToken = default);
    Task<List<MonitoredSeries>> GetByProvider(Provider provider, CancellationToken cancellationToken = default);
    Task<List<ScheduledSeries>> GetScheduledSeries(Provider provider, CancellationToken cancellationToken = default);
    Task<List<string>> GetScheduledExternalIds(Provider provider, CancellationToken cancellationToken = default);
    Task<MonitoredSeries?> GetByTitle(string title, Provider provider, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns all chapters that have <see cref="MonitoredChapter.Status"/> equal to <see cref="MonitoredChapterStatus.Upcoming"/>
    /// </summary>
    /// <param name="cancellationToken"></param>
    /// <returns></returns>
    Task<List<MonitoredChapter>> GetUpcomingChapters(CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns all chapters that (should) have <see cref="MonitoredChapter.Status"/> equal to <see cref="MonitoredChapterStatus.Missing"/>
    /// </summary>
    /// <param name="pagination"></param>
    /// <param name="cancellationToken"></param>
    /// <returns></returns>
    Task<PagedList<MonitoredChapterDto>> GetMissingChapters(PaginationParams pagination, CancellationToken cancellationToken = default);
    Task<bool> CheckDuplicateSeries(Guid? current, CreateOrUpdateMonitoredSeriesDto dto, CancellationToken cancellationToken = default);

    Task<HashSet<string>> GetMonitoredExternalIds(IEnumerable<string> externalIds, CancellationToken cancellationToken = default);
    Task<HashSet<(Format Format, string NormalizedTitle)>> GetMonitoredTitles(IEnumerable<string> normalizedTitles, CancellationToken cancellationToken = default);

    void RemoveRange(IEnumerable<MonitoredChapter> chapters);
}

[Flags]
public enum MonitoredSeriesIncludes
{
    None = 0,
    Chapters = 1 << 0,
}

/// <summary>
/// What the metadata refresh needs to know up front, the series itself is loaded when it is refreshed
/// </summary>
public sealed record SeriesRefreshInfo(Guid Id, string Title, Provider Provider);

/// <summary>
/// Ids of monitored series by their external (metadata provider) id
/// </summary>
public sealed record ExternalIdLookup(Dictionary<int, Guid> MangaBaka, Dictionary<int, Guid> Hardcover, Dictionary<(Format Format, string NormalizedTitle), Guid> ByTitle);
