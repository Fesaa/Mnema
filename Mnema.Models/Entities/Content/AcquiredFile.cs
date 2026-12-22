using System;
using Microsoft.EntityFrameworkCore;
using Mnema.Models.Entities.Interfaces;
using Mnema.Models.Publication;

namespace Mnema.Models.Entities.Content;

[Index(nameof(ImportedPath))]
public class AcquiredFile: IDatabaseEntity, IHasPositionMarkers
{
    public Guid Id { get; set; }

    public Guid AcquiredReleaseId { get; set; }
    public AcquiredRelease AcquiredRelease { get; set; } = null!;

    /// <summary>
    /// Original file name
    /// </summary>
    public required string FileName { get; set; }

    public required string SourcePath { get; set; }
    public long FileSize { get; set; }

    public string VolumeMarker { get; set; } = string.Empty;
    public string ChapterMarker { get; set; } = string.Empty;

    public required AcquiredFileState State { get; set; }

    public int? ScoreAtGrab { get; set; }

    /// <summary>
    /// Current path in the library, null until imported
    /// </summary>
    public string? ImportedPath { get; set; }
}

public enum AcquiredFileState
{
    Pending = 0,
    Imported = 1,
    Superseded = 2,
    Skipped = 3,
    Failed = 4,
}
