using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Runtime.Serialization;
using Mnema.Common.Extensions;
using Mnema.Models.Entities;

namespace Mnema.Metadata.Mangabaka;

public enum MangabakaPublicationStatus
{
    [EnumMember(Value = "completed")]
    Completed,
    [EnumMember(Value = "releasing")]
    Releasing,
    [EnumMember(Value = "cancelled")]
    Cancelled,
    [EnumMember(Value = "hiatus")]
    Hiatus,
    [EnumMember(Value = "upcoming")]
    Upcoming,
    [EnumMember(Value = "unknown")]
    Unknown,
}

public static class MangabakaPublicationStatusExtensions
{
    public static bool HasFinalCount(this MangabakaPublicationStatus status)
    {
        return status is MangabakaPublicationStatus.Completed or MangabakaPublicationStatus.Cancelled;
    }
}

internal enum MangabakaTagWeight
{
    [EnumMember(Value = "core")]
    Core,
    [EnumMember(Value = "defining")]
    Defining,
    [EnumMember(Value = "recurrent")]
    Recurrent,
    [EnumMember(Value = "incidental")]
    Incidental,
    [EnumMember(Value = "unweighted")]
    Unweighted
}

internal enum MangabakaType
{
    [EnumMember(Value = "manhwa")]
    Manhwa,
    [EnumMember(Value = "manga")]
    Manga,
    [EnumMember(Value = "manhua")]
    Manhua,
    [EnumMember(Value = "other")]
    Other,
    [EnumMember(Value = "oel")]
    Oel,
    [EnumMember(Value = "novel")]
    Novel
}

internal enum MangabakaContentRating
{
    [EnumMember(Value = "safe")]
    Safe,
    [EnumMember(Value = "suggestive")]
    Suggestive,
    [EnumMember(Value = "erotica")]
    Erotica,
    [EnumMember(Value = "pornographic")]
    Pornographic,
}

[Table("series")]
internal class MangabakaSeries
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("published_start_date")]
    public DateOnly? StartDate { get; set; }

    [Column("cover_url_template")]
    public string? CoverUrlTemplate { get; set; }

    [Column("authors")]
    public List<string>? Authors { get; set; }

    [Column("artists")]
    public List<string>? Artists { get; set; }

    [Column("description")]
    public string? Description { get; set; }

    [Column("status")]
    public MangabakaPublicationStatus Status { get; set; }

    [Column("content_rating")]
    public MangabakaContentRating ContentRating { get; set; }

    [Column("type")]
    public MangabakaType Type { get; set; }

    [Column("original_language")]
    public string? OriginalLanguage { get; set; }

    [Column("final_volume")]
    public double? FinalVolume { get; set; }

    [Column("total_chapters")]
    public double? TotalChapters { get; set; }

    public List<MangabakaTitle> Titles { get; set; } = [];
    public List<MangabakaSource> Sources { get; set; } = [];
    public List<MangabakaSeriesTag> Tags { get; set; } = [];
    public List<MangabakaSeriesPublisher> Publishers { get; set; } = [];
    public List<MangabakaLink> Links { get; set; } = [];

    [NotMapped]
    public string? NativeLanguage => Titles.FirstOrDefault(t => t.IsNative)?.Language.RemoveSuffix("-latn", StringComparison.OrdinalIgnoreCase);

    public string? SourceId(string provider) => Sources.FirstOrDefault(s => s.Provider == provider)?.Id;
}

[Table("series_titles")]
public class MangabakaTitle
{
    [Column("series_id")]
    public int SeriesId { get; set; }

    [Column("position")]
    public int Position { get; set; }

    [Column("language")]
    public string Language { get; set; } = string.Empty;

    [Column("traits")]
    public List<string> Traits { get; set; } = [];

    [Column("title")]
    public string Title { get; set; } = string.Empty;

    [Column("is_primary")]
    public bool IsPrimary { get; set; }

    [NotMapped]
    public bool IsNative => Traits.Contains("native", StringComparer.InvariantCultureIgnoreCase);
}

/// <summary>
/// The id of a series on another website
/// </summary>
[Table("series_sources")]
internal class MangabakaSource
{
    public const string Anilist = "anilist";
    public const string MyAnimeList = "my_anime_list";
    public const string MangaUpdates = "manga_updates";

    [Column("series_id")]
    public int SeriesId { get; set; }

    [Column("provider")]
    public string Provider { get; set; } = string.Empty;

    [Column("id")]
    public string? Id { get; set; }
}

[Table("tags")]
internal class MangabakaTag
{
    [Key]
    [Column("id")]
    public long Id { get; set; }

    [Column("name")]
    public string Name { get; set; } = string.Empty;

    [Column("is_genre")]
    public bool IsGenre { get; set; }

    [Column("content_rating")]
    public MangabakaContentRating ContentRating { get; set; }
}

[Table("series_tags")]
internal class MangabakaSeriesTag
{
    [Column("series_id")]
    public int SeriesId { get; set; }

    [Column("position")]
    public int Position { get; set; }

    [Column("tag_id")]
    public long TagId { get; set; }

    [Column("weight")]
    public MangabakaTagWeight Weight { get; set; }

    public MangabakaTag Tag { get; set; } = null!;
}

[Table("publishers")]
internal class MangabakaPublisher
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("name")]
    public string Name { get; set; } = string.Empty;
}

[Table("series_publishers")]
internal class MangabakaSeriesPublisher
{
    [Column("series_id")]
    public int SeriesId { get; set; }

    [Column("position")]
    public int Position { get; set; }

    [Column("publisher_id")]
    public int? PublisherId { get; set; }

    [Column("language")]
    public string? Language { get; set; }

    public MangabakaPublisher? Publisher { get; set; }
}

[Table("series_links")]
internal class MangabakaLink : ILinkInfo
{
    [Column("series_id")]
    public int SeriesId { get; set; }

    [Column("position")]
    public int Position { get; set; }

    [Column("id")]
    public string Id { get; set; } = string.Empty;

    [Column("url")]
    public string Url { get; set; } = string.Empty;

    [Column("language")]
    public string Language { get; set; } = string.Empty;
}

/// <summary>
/// Merged series are not present in the series table, only their id and the series they were merged into are kept
/// </summary>
[Table("series_merged")]
internal class MangabakaMergedSeries
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("merged_with")]
    public int MergedWith { get; set; }
}
