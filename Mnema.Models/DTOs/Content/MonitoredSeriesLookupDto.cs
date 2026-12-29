using System.Text.Json.Serialization;
using System;
using Mnema.Models.Enums;
using Mnema.Models.Internal;

namespace Mnema.Models.DTOs.Content;

public sealed record MonitoredSeriesLookupDto
{
    public Guid Id { get; init; }
    public required string Title { get; init; }
    [JsonConverter(typeof(ImageUrlConverter))]
    public string? CoverUrl { get; init; }
    public Provider Provider { get; init; }
}
