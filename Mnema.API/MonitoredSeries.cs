using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Mnema.Common;
using Mnema.Common.Helpers;
using Mnema.Models.DTOs.Content;
using Mnema.Models.DTOs.UI;
using Mnema.Models.Entities.Content;
using Mnema.Models.Enums;

namespace Mnema.API;

[Flags]
public enum MonitoredSeriesIncludes
{
    Chapters = 0,
}

/// <summary>
/// Ids of monitored series by their external (metadata provider) id
/// </summary>
public sealed record ExternalIdLookup(Dictionary<int, Guid> MangaBaka, Dictionary<int, Guid> Hardcover);

public interface IMonitoredSeriesRepository: INavigationalEntityRepository<MonitoredSeries, MonitoredSeriesDto, MonitoredSeriesIncludes>
{
    Task<PagedList<MonitoredSeriesDto>> GetMonitoredSeriesDtosForUser(string query, Provider? provider, PaginationParams pagination, CancellationToken cancellationToken);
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

    void RemoveRange(IEnumerable<MonitoredChapter> chapters);
}

public interface IMonitoredSeriesService
{
    public static readonly ImmutableArray<Provider> SupportedProviders =
    [
        .. typeof(Provider)
            .GetFields()
            .Where(f => f.IsStatic && f.GetCustomAttribute<ObsoleteAttribute>() == null)
            .Select(f => (Provider)f.GetRawConstantValue()!)
    ];

    Task UpdateMonitoredSeries(CreateOrUpdateMonitoredSeriesDto dto, CancellationToken cancellationToken = default);
    Task<Guid> CreateMonitoredSeries(CreateOrUpdateMonitoredSeriesDto dto, CancellationToken cancellationToken = default);
    Task UpdateFileMetadata(Guid id, string path, FileMetadataDto metadata, CancellationToken cancellationToken);

    /// <summary>
    /// Rewrites the ComicInfo of every file of this series with the current upstream metadata. Files are never renamed
    /// </summary>
    Task<UpdateFilesMetadataResultDto> UpdateAllFileMetadata(Guid id, CancellationToken ct = default);

    Task CombineChapters(Guid id, IReadOnlyCollection<Guid> chapterIds, CancellationToken ct = default);

    /// <summary>
    /// Returns all files of this series (matched to a chapter or not) whose name does not match the naming preferences
    /// </summary>
    Task<List<RenameFileDto>> GetRenamePreview(Guid id, CancellationToken ct = default);

    /// <summary>
    /// Renames the given files (by current path) to match the naming preferences
    /// </summary>
    Task<RenameFilesResultDto> RenameFiles(Guid id, IReadOnlyCollection<string> paths, CancellationToken ct = default);
    FormDefinition GetForm();
    Task<FormDefinition> GetMetadataForm(Provider provider, CancellationToken cancellationToken = default);

    Task EnrichWithMetadata(Guid guid, CancellationToken cancellationToken = default);
    Task StartDownload(Guid seriesId, bool firstDownload, CancellationToken ct = default);
}

public static class MonitoredSeriesExtensions
{
    /// <summary>
    /// The (sanitized) name of the directory the series lives in, inside its BaseDir. The
    /// <see cref="RequestConstants.DirectoryOverwrite"/> if set, otherwise the title
    /// </summary>
    public static string DirectoryName(this MonitoredSeries monitoredSeries, string title)
        => monitoredSeries.Metadata.GetKey(RequestConstants.DirectoryOverwrite) ?? PathHelper.SanitizeSegment(title);

    public static MetadataBag MetadataForDownloadRequest(this MonitoredSeries monitoredSeries)
    {
        // When adding/removing/updating any keys here also update in monitored series component in the UI
        // As this calls the default download flow with a constructed metadata bag there

        var bag = monitoredSeries.Metadata;
        bag.SetKey(RequestConstants.HardcoverSeriesIdKey, monitoredSeries.HardcoverId);
        bag.SetKey(RequestConstants.MangaBakaKey, monitoredSeries.MangaBakaId);
        bag.SetKey(RequestConstants.ExternalIdKey, monitoredSeries.ExternalId);
        bag.SetKey(RequestConstants.FormatKey, monitoredSeries.Format);
        bag.SetKey(RequestConstants.ContentFormatKey, monitoredSeries.ContentFormat);
        bag.SetKey(RequestConstants.TitleOverride, monitoredSeries.TitleOverride);
        bag.SetKey(RequestConstants.MonitoredSeriesId, monitoredSeries.Id);
        bag.SetKey(RequestConstants.MangaBakaCollectionIdKey, monitoredSeries.MangaBakaCollectionId);
        bag.SetIfNotPresent(RequestConstants.IgnoreNonMatchedVolumes, true);

        return bag;
    }
}
