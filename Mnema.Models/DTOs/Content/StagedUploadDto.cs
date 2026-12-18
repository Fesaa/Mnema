using System;
using System.Collections.Generic;

namespace Mnema.Models.DTOs.Content;

public sealed class StagedUploadDto
{
    public required Guid Id { get; init; }
    public required List<StagedUploadFileDto> Files { get; init; }
    public required List<StagedUploadBookDto> Books { get; init; }
}

public sealed class StagedUploadFileDto
{
    public required string Path { get; init; }
    public required string FileName { get; init; }
    public required long FileSize { get; init; }
    public required string VolumeMarker { get; init; }
    public required string ChapterMarker { get; init; }
    public int? MatchedBookIndex { get; init; }
}

public sealed class StagedUploadBookDto
{
    public required string VolumeMarker { get; init; }
    public required string ChapterMarker { get; init; }
    public required string Title { get; init; }
}
