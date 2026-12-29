using System.Text.Json.Serialization;
using System;
using Mnema.Models.Entities.Content;
using Mnema.Models.Enums;
using Mnema.Models.Internal;

namespace Mnema.Models.DTOs.Content;

public class ChapterPurchaseDto
{
    public Guid Id { get; set; }

    /// <summary>
    /// Null if the series has been deleted
    /// </summary>
    public Guid? MonitoredSeriesId { get; set; }
    public required string SeriesTitle { get; set; }

    public Provider Provider { get; set; }
    /// <summary>
    /// Id of the series on the provider
    /// </summary>
    public required string ExternalId { get; set; }

    public required string Title { get; set; }
    [JsonConverter(typeof(ImageUrlConverter))]
    public string? CoverUrl { get; set; }
    public int Order { get; set; }
    public int? Price { get; set; }

    public ChapterPurchaseState State { get; set; }
    public string? FailureReason { get; set; }

    public DateTime CreatedUtc { get; set; }
}

public sealed record ChapterPurchaseStateCountDto(ChapterPurchaseState State, int Count);
