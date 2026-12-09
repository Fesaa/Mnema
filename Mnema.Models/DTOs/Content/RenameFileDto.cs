using System;
using System.Collections.Generic;

namespace Mnema.Models.DTOs.Content;

/// <summary>
/// A file on disk whose name does not match the configured naming format
/// </summary>
public sealed record RenameFileDto
{
    /// <summary>
    /// Current path, relative to the base directory
    /// </summary>
    public required string CurrentPath { get; init; }
    /// <summary>
    /// Proposed path, relative to the base directory
    /// </summary>
    public required string NewPath { get; init; }
    /// <summary>
    /// The monitored chapters backed by this file
    /// </summary>
    public required List<Guid> ChapterIds { get; init; }
}

public sealed record RenameFilesDto
{
    /// <summary>
    /// The <see cref="RenameFileDto.CurrentPath"/> of every file to rename
    /// </summary>
    public required List<string> Paths { get; init; }
}

public sealed record RenameFilesResultDto
{
    public required int Renamed { get; init; }
    public required List<string> Errors { get; init; }
}

public sealed record UpdateFilesMetadataResultDto
{
    public required int Updated { get; init; }
    public required int Skipped { get; init; }
    public required List<string> Errors { get; init; }
}
