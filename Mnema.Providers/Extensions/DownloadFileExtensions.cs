using System.Collections.Generic;
using System.Linq;
using Mnema.API.Content.Releases;
using Mnema.Models.Entities.Content;

namespace Mnema.Providers.Extensions;

internal static class DownloadFileExtensions
{
    public static List<TrackedFile> ToTrackedFiles(this IEnumerable<DownloadFile> files, bool importRan) => files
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
