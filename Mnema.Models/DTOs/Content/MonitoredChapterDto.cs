using System.Text.Json.Serialization;
using System;
using Mnema.Models.Entities.Content;
using Mnema.Models.Entities.Interfaces;
using Mnema.Models.Internal;
using Mnema.Models.Publication;

namespace Mnema.Models.DTOs.Content;

public class MonitoredChapterDto: IDatabaseEntity, IHasPositionMarkers
{
    public Guid Id { get; set; }
    public string ExternalId { get; set; }

    public Guid SeriesId { get; set; }
    public string SeriesTitle { get; set; }

    public MonitoredChapterStatus Status { get; set; }

    public string Title { get; set; }
    public string Summary { get; set; }

    public string Volume { get; set; }
    public string Chapter { get; set; }

    [JsonConverter(typeof(ImageUrlConverter))]
    public string? CoverUrl { get; set; }
    public string? RefUrl { get; set; }

    public string? FilePath { get; set; }
    /// <summary>
    /// Title of the torrent release the file came from, null if not known
    /// </summary>
    public string? ReleaseTitle { get; set; }
    public float SortOrder { get; set; }

    /// <summary>
    /// Chapters without a release date are considered available
    /// </summary>
    public DateTime? ReleaseDate { get; set; }
    public int? Price { get; set; }

    public DateTime CreatedUtc { get; set; }
    public DateTime LastModifiedUtc { get; set; }

    public string VolumeMarker  => Volume;
    public string ChapterMarker => Chapter;
}
