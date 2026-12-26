using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Mnema.Common.Helpers;
using Mnema.Common;
using Mnema.Models.DTOs.Content;
using Mnema.Models.DTOs.UI;
using Mnema.Models.Enums;

namespace Mnema.API.Monitoring;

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
    Task<List<CreateMonitoredSeriesResult>> CreateMonitoredSeries(IReadOnlyList<CreateOrUpdateMonitoredSeriesDto> dtos, CancellationToken cancellationToken = default);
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

    /// <summary>
    /// Same as <see cref="EnrichWithMetadata"/>, without starting an activity
    /// </summary>
    Task RefreshMetadata(Guid guid, CancellationToken cancellationToken = default);
    Task StartDownload(Guid seriesId, bool firstDownload, CancellationToken ct = default);

    /// <summary>
    /// Buys a locked chapter for the given price, and downloads it
    /// </summary>
    Task BuyChapter(Guid seriesId, Guid chapterId, int price, CancellationToken ct = default);

    /// <summary>
    /// Waits for the current download of the series, as that may not include the chapter
    /// </summary>
    Task DownloadBoughtChapter(Guid seriesId, Guid chapterId, CancellationToken ct = default);

    /// <summary>
    /// Queues a search for everything the series is missing, unless there already is one
    /// </summary>
    Task SearchForMissing(Guid seriesId, MetadataBag? metadata = null, CancellationToken ct = default);
}
