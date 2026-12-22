using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Mnema.Models.Entities.Content;
using Mnema.Models.Enums;

namespace Mnema.API.Content.Releases;

public interface IAcquisitionTracker
{
    Task Started(AcquiredRelease release, IReadOnlyList<TrackedFile> files);

    Task FilesFound(AcquisitionTarget target, IReadOnlyList<TrackedFile> files);
    Task Finished(AcquisitionTarget target, IReadOnlyList<TrackedFile> files, string? error = null, IReadOnlyList<string>? removedPaths = null);
    Task Failed(AcquisitionTarget target, string reason);
    Task Cancelled(AcquisitionTarget target, string reason);
    Task FailInterrupted(DateTime startedUtc);
    Task RemoveLostTorrents();
}

public sealed record AcquisitionTarget(Guid? ReleaseId, Provider Provider, string ExternalId, Guid? MonitoredSeriesId = null);

public sealed record TrackedFile
{
    public required string FileName { get; init; }
    /// <summary>
    /// Unique inside the download
    /// </summary>
    public required string SourcePath { get; init; }
    public long FileSize { get; init; }
    public string VolumeMarker { get; init; } = string.Empty;
    public string ChapterMarker { get; init; } = string.Empty;
    public required AcquiredFileState State { get; init; }
    /// <summary>
    /// User path in the library
    /// </summary>
    public string? ImportedPath { get; init; }
    /// <summary>
    /// The id of the release on the provider, if the file is one (I.e. chapter id)
    /// </summary>
    public string? ReleaseId { get; init; }
}
