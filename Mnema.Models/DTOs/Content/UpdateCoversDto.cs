using System.Text.Json.Serialization;
using System;
using System.Collections.Generic;
using Mnema.Models.Internal;

namespace Mnema.Models.DTOs.Content;

public sealed record UpdateCoversDto
{
    public required List<Guid> ChapterIds { get; init; }
    [JsonConverter(typeof(ImageUrlConverter))]
    public required string CoverUrl { get; init; }
}
