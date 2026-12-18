using Mnema.Models.Enums;

namespace Mnema.Models.DTOs.External;

public sealed record MetadataSearchDto(string Query, MetadataKind Kind = MetadataKind.Series);
