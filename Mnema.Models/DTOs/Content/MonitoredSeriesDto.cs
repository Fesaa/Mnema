using System.Text.Json.Serialization;
using System;
using System.Collections.Generic;
using Mnema.Common;
using Mnema.Models.Entities.Content;
using Mnema.Models.Entities.Interfaces;
using Mnema.Models.Enums;
using Mnema.Models.Internal;
using Mnema.Models.Publication;

namespace Mnema.Models.DTOs.Content;

public sealed record MonitoredSeriesDto: IDatabaseEntity
{
    public Guid Id { get; set; }

    /// <inheritdoc cref="MonitoredSeries.Title" />
    public required string Title { get; init; }
    public string NormalizedTitle { get; set; }
    public string Summary { get; init; }
    [JsonConverter(typeof(ImageUrlConverter))]
    public string? CoverUrl { get; init; }
    [JsonConverter(typeof(ImageUrlConverter))]
    public string? BackgroundUrl { get; init; }
    /// <inheritdoc cref="MonitoredSeries.BackgroundOverlayUrl" />
    [JsonConverter(typeof(ImageUrlConverter))]
    public string? BackgroundOverlayUrl { get; init; }
    public string? RefUrl { get; init; }

    /// <inheritdoc cref="MonitoredSeries.Provider" />
    public Provider Provider { get; init; }

    /// <inheritdoc cref="MonitoredSeries.BaseDir" />
    public required string BaseDir { get; init; }

    public ContentFormat ContentFormat { get; init; }
    public Format Format { get; init; }
    /// <inheritdoc cref="MonitoredSeries.ReleaseProfileId" />
    public Guid? ReleaseProfileId { get; init; }

    /// <inheritdoc cref="MonitoredSeries.PublicationStatus" />
    public PublicationStatus PublicationStatus { get; init; }

    /// <inheritdoc cref="MonitoredSeries.SearchTitles" />
    public List<string> ValidTitles { get; init; }

    public string HardcoverId { get; init; }
    public string MangaBakaId { get; init; }
    /// <inheritdoc cref="MonitoredSeries.MangaBakaCollectionId" />
    public string? MangaBakaCollectionId { get; init; }
    /// <inheritdoc cref="MonitoredSeries.ExternalId" />
    public string ExternalId { get; set; }
    public string TitleOverride { get; init; }

    /// <inheritdoc cref="MonitoredSeries.Metadata" />
    public MetadataBag Metadata { get; set; }


    public DateTime CreatedUtc { get; init; }
    public DateTime LastModifiedUtc { get; init; }

    public DateTime LastDataRefreshUtc { get; init; }

    public List<MonitoredChapterDto> Chapters { get; init; }

    public List<RawFile> UnMatchedChapters { get; set; }
}
