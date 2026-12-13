using System;
using System.ComponentModel.DataAnnotations;
using Mnema.Common.Helpers;

namespace Mnema.Models.Internal;

public sealed record ApplicationConfiguration
{
    /// <summary>
    /// Root of the library. Leave empty to expose the whole file system (every drive on Windows),
    /// user paths are then absolute (<c>/data/manga</c>, <c>D:/Manga</c>)
    /// </summary>
    [Required(AllowEmptyStrings = true)]
    public string BaseDir { get; init; } = string.Empty;

    [Required]
    [Obsolete("Use ServerSettingKeys.DownloadDir")]
    public string DownloadDir { get; init; }

    [Required]
    public string PersistentStorage { get; init; }

    [Obsolete("Use ServerSettingKeys.Host")]
    public string Host { get; init; }

    /// <summary>
    /// Resolves a user path (relative to <see cref="BaseDir"/>, or absolute if it is empty) to a path on disk
    /// </summary>
    public string FullPath(string? userPath) => PathHelper.Combine(BaseDir, userPath);

    /// <summary>
    /// Converts a path on disk to the user path stored in the database, always using <c>/</c>
    /// </summary>
    public string UserPath(string fullPath) => PathHelper.ToRelative(fullPath, BaseDir);
}
