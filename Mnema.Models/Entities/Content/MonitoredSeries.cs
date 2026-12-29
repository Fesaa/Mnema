using System;
using System.Collections.Generic;
using Mnema.Common;
using Mnema.Models.Entities.Attributes;
using Mnema.Models.Entities.Interfaces;
using Mnema.Models.Enums;
using Mnema.Models.External;
using Mnema.Models.Publication;

namespace Mnema.Models.Entities.Content;

public interface IMonitoredSeriesMetadata
{
    Guid Id { get; }
    string HardcoverId { get; }
    string MangaBakaId { get; }
    string ExternalId { get; }
    string TitleOverride { get; }
    Format Format { get; }
    ContentFormat ContentFormat { get; }
    string? MangaBakaCollectionId { get; }
    MetadataBag Metadata { get; }
}

public class MonitoredSeries: IEntityDate, IDatabaseEntity, IMonitoredSeriesMetadata
{
    public Guid Id { get; set; }

    /// <summary>
    /// This title has no effect on actual downloads
    /// </summary>
    public required string Title { get; set; }
    [NormalizedFrom(nameof(Title))]
    public string NormalizedTitle { get; set; }
    public string Summary { get; set; }
    public string? CoverUrl { get; set; }
    public string? BackgroundUrl { get; set; }
    /// <summary>
    /// Transparent image to show on top of <see cref="BackgroundUrl"/>, some providers split their background in two
    /// </summary>
    public string? BackgroundOverlayUrl { get; set; }
    public string? RefUrl { get; set; }

    /// <summary>
    /// Provider this release may be found on
    /// </summary>
    public Provider Provider { get; set; }

    /// <summary>
    ///     The directory to download the content in
    /// </summary>
    public required string BaseDir { get; set; }

    public ContentFormat ContentFormat { get; set; }
    public Format Format { get; set; }

    public Guid? ReleaseProfileId { get; set; }

    /// <summary>
    /// Whether the series is still being published, as reported by the metadata provider. Unknown until the metadata has been loaded
    /// </summary>
    public PublicationStatus PublicationStatus { get; set; } = PublicationStatus.Unknown;

    /// <summary>
    /// Titles that are considered valid for this release. I.e., Translated, original, romanized, etc.
    /// </summary>
    /// <remarks>You can use the auto-complete in the UI to load from metadata providers</remarks>
    [Obsolete("Use SearchTitles")]
    public List<string> ValidTitles { get; set; } = [];

    /// <summary>
    /// Titles to match against
    /// </summary>
    public List<SearchTitle> SearchTitles { get; set; } = [];

    public string HardcoverId { get; set; }
    public string MangaBakaId { get; set; }

    public const string NoMangaBakaCollection = "none";

    /// <summary>
    ///     Optional link to a specific Mangabaka collection. When set, this collection is used instead of the
    ///     automatically selected one. <see cref="NoMangaBakaCollection"/> uses none at all.
    /// </summary>
    public string? MangaBakaCollectionId { get; set; }
    /// <summary>
    /// This is the ID from a <see cref="Enums.Provider"/>. This only makes sense for Mangadex, etc. Not for torrent sites
    /// </summary>
    public string ExternalId { get; set; }
    public string TitleOverride { get; set; }

    /// <summary>
    /// This holds metadata for the download option from the <see cref="Provider"/>. Some options will be filtered out
    /// as they're stored in the object itself.
    /// </summary>
    [JsonColumn]
    public MetadataBag Metadata { get; set; }


    public DateTime CreatedUtc { get; set; }
    public DateTime LastModifiedUtc { get; set; }

    public DateTime LastDataRefreshUtc { get; set; }

    public List<MonitoredChapter> Chapters { get; set; }

    [JsonColumn]
    public List<RawFile> UnMatchedChapters { get; set; }
}

public sealed record RawFile: IHasPositionMarkers
{
    public string Path { get; set; }
    public string? Chapter { get; set; }
    public string? Volume { get; set; }
    public ComicInfo? ComicInfo { get; set; }
    public int SortOrder { get; set; }

    public string VolumeMarker => Volume ?? string.Empty;
    public string ChapterMarker => Chapter ?? string.Empty;
}
