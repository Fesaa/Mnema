using System;
using System.Collections.Generic;
using Mnema.Models.Entities.Content;
using Mnema.Models.Enums;

namespace Mnema.Models.DTOs.Content;

public class AcquiredReleaseDto
{
    public Guid Id { get; set; }

    public Provider Provider { get; set; }
    public required string ReleaseId { get; set; }
    public required string Title { get; set; }

    /// <summary>
    /// Null if the series has been deleted
    /// </summary>
    public Guid? MonitoredSeriesId { get; set; }
    public string? SeriesTitle { get; set; }

    public AcquisitionOrigin Origin { get; set; }
    public AcquisitionState State { get; set; }
    public string? FailureReason { get; set; }

    public List<AcquiredFileDto> Files { get; set; } = [];

    public DateTime CreatedUtc { get; set; }
}

public class AcquiredFileDto
{
    public Guid Id { get; set; }

    /// <summary>
    /// Original file name
    /// </summary>
    public required string FileName { get; set; }
    public long FileSize { get; set; }
    public AcquiredFileState State { get; set; }
    public int? ScoreAtGrab { get; set; }

    /// <summary>
    /// Current path in the library, null until imported
    /// </summary>
    public string? ImportedPath { get; set; }
}

public sealed record AcquisitionStateCountDto(AcquisitionState State, int Count);
