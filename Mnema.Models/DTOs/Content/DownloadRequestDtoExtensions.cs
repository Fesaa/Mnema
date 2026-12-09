using System.IO;
using Mnema.Common.Helpers;

namespace Mnema.Models.DTOs.Content;

public static class DownloadRequestDtoExtensions
{
    /// <summary>
    /// The (sanitized) name of the directory the series lives in, inside the BaseDir. This is the
    /// <see cref="RequestConstants.DirectoryOverwrite"/> if set, otherwise the title
    /// </summary>
    public static string SeriesDirectoryName(this DownloadRequestDto request, string title)
        => request.GetKey(RequestConstants.DirectoryOverwrite) ?? PathHelper.SanitizeSegment(title);

    /// <summary>
    /// The user path of the series directory, relative to the global BaseDir
    /// </summary>
    public static string SeriesDirectory(this DownloadRequestDto request, string title)
        => Path.Join(request.BaseDir, request.SeriesDirectoryName(title));
}
