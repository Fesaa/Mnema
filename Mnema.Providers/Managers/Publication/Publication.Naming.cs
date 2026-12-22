using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Extensions.DependencyInjection;
using Mnema.API.Content.Parsing;
using Mnema.Common.Helpers;
using Mnema.Models.DTOs.Content;
using Mnema.Models.Publication;

namespace Mnema.Providers.Managers.Publication;

internal partial class Publication
{
    private readonly INamingService _namingService = scope.ServiceProvider.GetRequiredService<INamingService>();

    [Obsolete("Do not use for new stuff, only for MP compat")]
    private string VolumeDir(Chapter chapter)
        => _namingService.GetVolumeDirectoryName(Title, chapter.VolumeMarker);

    private readonly Dictionary<string, string> _stagingPaths = new();
    private readonly Dictionary<string, Chapter> _downloadedChapters = new();

    internal string StagingRoot
    {
        get => Path.Join(downloadDir, field);
    } = Guid.NewGuid().ToString("N");

    /// <summary>
    /// The directory the chapter is downloaded into. This is NOT the final location after download!
    /// </summary>
    private string ChapterPath(Chapter chapter)
        => Path.Join(StagingRoot, PathHelper.SanitizeSegment(ChapterFileName(chapter)));

    /// <summary>
    /// The user path (relative to the global BaseDir, without extension) the finished chapter ends up at
    /// </summary>
    private string ChapterUserPath(Chapter chapter)
        => Path.Join(Request.BaseDir, PathHelper.SanitizeSegment(Request.SeriesDirectoryName(Title)),
            PathHelper.SanitizeSegment(ChapterFileName(chapter)));

    private string ChapterFileName(Chapter chapter)
        => _namingService.GetChapterFileName(Preferences, Title, chapter,
            Request.Metadata.GetKey(RequestConstants.ContentFormatKey), DownloadedPaths.AsReadOnly());
}
