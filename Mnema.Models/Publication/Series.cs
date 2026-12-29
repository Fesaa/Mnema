using System.Collections.Generic;
using System.Text.Json.Serialization;
using Mnema.Models.Enums;
using Mnema.Models.Internal;

namespace Mnema.Models.Publication;

public record Series
{
    public required string Id { get; set; }
    public required string Title { get; set; }
    public string? LocalizedSeries { get; set; }
    public required string Summary { get; set; }
    public string OriginalLanguage { get; set; } = string.Empty;

    [JsonConverter(typeof(ImageUrlConverter))]
    public string? CoverUrl { get; set; }
    [JsonConverter(typeof(ImageUrlConverter))]
    public string? BackgroundUrl { get; set; }
    /// <summary>
    /// Transparent image to show on top of <see cref="BackgroundUrl"/>, some providers split their background in two
    /// </summary>
    [JsonConverter(typeof(ImageUrlConverter))]
    public string? BackgroundOverlayUrl { get; set; }
    public string? RefUrl { get; set; }

    public required PublicationStatus Status { get; set; }
    public PublicationStatus? TranslationStatus { get; set; }

    public int? Year { get; set; }

    public float? HighestVolumeNumber { get; set; }
    public float? HighestChapterNumber { get; set; }

    public AgeRating? AgeRating { get; set; }
    public required IList<Tag> Tags { get; set; }
    public required IList<Person> People { get; set; }
    public required IList<string> Links { get; set; }

    public required IList<Chapter> Chapters { get; set; }

    /// <summary>
    /// The format of the content
    /// </summary>
    /// <remarks>Accurate for <see cref="MetadataProvider.Mangabaka"/></remarks>
    /// <remarks>Best guess for <see cref="MetadataProvider.Hardcover"/></remarks>
    public ContentFormat? ContentFormat { get; set; }
}
