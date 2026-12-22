using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore;
using Mnema.Models.Entities.Interfaces;
using Mnema.Models.Enums;

namespace Mnema.Models.Entities.Content;

[Index(nameof(ExternalId))]
[Index(nameof(Provider), nameof(ReleaseId))]
public class AcquiredRelease: IEntityDate, IDatabaseEntity
{
    public Guid Id { get; set; }

    public Guid? MonitoredSeriesId { get; set; }
    public MonitoredSeries? MonitoredSeries { get; set; }

    public Guid? ReleaseProfileId { get; set; }

    public required Provider Provider { get; set; }

    /// <summary>
    /// The id that uniquely defines the release on the provider (I.e. chapter id)
    /// </summary>
    /// <remarks>Not unique, the same release can be acquired again by hand</remarks>
    public required string ReleaseId { get; set; }

    /// <summary>
    /// The id the content is downloaded with (I.e. torrent hash, or series id)
    /// </summary>
    public required string ExternalId { get; set; }

    public required string Title { get; set; }

    public string? DownloadUrl { get; set; }

    /// <summary>
    /// Time this release was published
    /// </summary>
    /// <remarks>This must be UTC</remarks>
    public DateTime? ReleaseDate { get; set; }

    public required AcquisitionOrigin Origin { get; set; }
    public required AcquisitionState State { get; set; }
    public string? FailureReason { get; set; }
    public DateTime? ImportedUtc { get; set; }

    public List<AcquiredFile> Files { get; set; } = [];

    public DateTime CreatedUtc { get; set; }
    public DateTime LastModifiedUtc { get; set; }
}

public enum AcquisitionOrigin
{
    Feed = 0,
    Manual = 1,
    Search = 2,
    Assigned = 3,
}

public enum AcquisitionState
{
    Pending = 0,
    Imported = 1,
    Failed = 2,
    Cancelled = 3,
}
