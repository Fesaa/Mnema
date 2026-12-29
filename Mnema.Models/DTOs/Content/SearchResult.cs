using System.Text.Json.Serialization;
using System;
using System.Collections.Generic;
using Mnema.Models.Enums;
using Mnema.Models.Internal;

namespace Mnema.Models.DTOs.Content;

public sealed record SearchResult
{
    public required string Id { get; set; }
    /// <summary>
    /// I.e. Torrent magnet url
    /// </summary>
    public string? DownloadUrl { get; set; }
    public required string Name { get; set; }
    public required Provider Provider { get; set; }

    public string? Description { get; set; }
    public string? Size { get; set; }
    public IList<string> Tags { get; set; } = [];
    public string? Url { get; set; }
    [JsonConverter(typeof(ImageUrlConverter))]
    public string ImageUrl { get; set; } = string.Empty;

    public DateTime? ReleaseDate { get; set; }

    public Guid? MonitoredSeriesId { get; set; }
}
