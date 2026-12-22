using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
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
    Task<PagedList<MonitoredSeriesDto>> GetMonitoredSeriesDtosForUser(MonitoredSeriesSearchQueryDto searchQueryDto, PaginationParams pagination, CancellationToken cancellationToken);
    Task<List<MonitoredSeriesLookupDto>> LookupMonitoredSeries(string query, int limit, CancellationToken cancellationToken);
    Task<bool> AnyWithoutExternalIdAsync(CancellationToken cancellationToken = default);
    Task<List<Provider>> GetProviders(CancellationToken cancellationToken = default);
    Task<List<MonitoredSeries>> GetSeriesEligibleForRefresh(CancellationToken cancellationToken = default);
    Task<List<MonitoredSeries>> GetByHardcoverIds(List<string> ids, CancellationToken cancellationToken = default);
    Task<List<MonitoredSeries>> GetByMangaBakaIds(List<string> ids, CancellationToken cancellationToken = default);
    Task<List<MonitoredSeries>> GetByExternalIds(List<string> ids, Provider provider, CancellationToken cancellationToken = default);
    /// <summary>
    /// Every monitored series by its MangaBaka and Hardcover id, to check many series without a query each
    /// </summary>
    Task<ExternalIdLookup> GetExternalIdLookup(CancellationToken cancellationToken = default);
    Task<MonitoredSeries?> GetByMetadataIds(string hardcoverId, string mangaBakaId, CancellationToken cancellationToken = default);
    Task<List<MonitoredSeries>> GetByProvider(Provider provider, CancellationToken cancellationToken = default);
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
    Chapters = 0,
}

/// <summary>
/// Ids of monitored series by their external (metadata provider) id
/// </summary>
public sealed record ExternalIdLookup(Dictionary<int, Guid> MangaBaka, Dictionary<int, Guid> Hardcover, Dictionary<(Format Format, string NormalizedTitle), Guid> ByTitle);
