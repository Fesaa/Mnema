using System.Text.Json.Serialization;
using System;
using Mnema.Models.Enums;
using Mnema.Models.Internal;
using Mnema.Models.Publication;

namespace Mnema.Models.DTOs.Content;

public sealed record MonitoredSeriesListItemDto
{
    public Guid Id { get; init; }
    public required string Title { get; init; }
    public required string NormalizedTitle { get; init; }
    [JsonConverter(typeof(ImageUrlConverter))]
    public string? CoverUrl { get; init; }
    public Provider Provider { get; init; }
    public PublicationStatus PublicationStatus { get; init; }
    public int OwnedChapters { get; init; }
    /// <summary>
    /// Excludes locked chapters
    /// </summary>
    public int TotalChapters { get; init; }
    public DateTime? NextReleaseDate { get; init; }
}
