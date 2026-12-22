using System;
using System.Collections.Generic;
using System.Linq;
using Mnema.API.Content.Releases;
using Mnema.Common;
using Mnema.Models.DTOs.Content;
using Mnema.Models.Entities.Content;
using Mnema.Models.Enums;

namespace Mnema.Providers.Managers.QBit;

internal partial class QBitContentManager
{
    private static AcquisitionTarget ToTarget(DownloadRequestDto request)
        => ToTarget(request.AcquiredReleaseId, request.Provider, request.Id, request.Metadata);

    private static AcquisitionTarget ToTarget(ExternalDownload externalDownload)
        => ToTarget(externalDownload.AcquiredReleaseId, externalDownload.Provider, externalDownload.ExternalId, externalDownload.Metadata);

    // Several series share the torrent of a grouped download, each with their own release
    private static AcquisitionTarget ToTarget(Guid? releaseId, Provider provider, string hash, MetadataBag metadata) => new(
        releaseId, provider, hash,
        metadata.GetKey(RequestConstants.IsGroupedDownload) ? metadata.GetKey(RequestConstants.MonitoredSeriesId) : null);

    private static List<TrackedFile> ToTrackedFiles(IEnumerable<DownloadFile> files, bool importRan) => files
        .Select(f => new TrackedFile
        {
            FileName = f.FileName,
            SourcePath = f.FullPath,
            FileSize = f.FileSize,
            VolumeMarker = f.VolumeMarker ?? string.Empty,
            ChapterMarker = f.ChapterMarker ?? string.Empty,
            ImportedPath = f.ImportedPath,
            State = f switch
            {
                { ImportedPath: not null } => AcquiredFileState.Imported,
                { Selected: false } or { Processed: true } => AcquiredFileState.Skipped,
                _ => importRan ? AcquiredFileState.Failed : AcquiredFileState.Pending,
            },
        })
        .ToList();
}
