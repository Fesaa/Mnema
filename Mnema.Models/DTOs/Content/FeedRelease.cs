using System;
using Mnema.Models.Enums;

namespace Mnema.Models.DTOs.Content;

public class FeedRelease
{
    public required Provider Provider { get; set; }

    /// <summary>
    /// The id that uniquely defines this release (I.e. chapter id). Used to match duplicates
    /// </summary>
    public required string ReleaseId { get; set; }

    /// <summary>
    /// Name of the release (I.e. chapter name)
    /// </summary>
    public string ReleaseName { get; set; } = string.Empty;

    /// <summary>
    /// Time this release was published
    /// </summary>
    /// <remarks>This must be UTC</remarks>
    public DateTime ReleaseDate { get; set; }

    /// <summary>
    /// The id that uniquely defines the content this release is part of (I.e. series id)
    /// </summary>
    /// <remarks>This is not required, releases from RSS feeds do not have this</remarks>
    public string? ContentId { get; set; }

    /// <summary>
    /// Name of the content (I.e. series name)
    /// </summary>
    public string ContentName { get; set; } = string.Empty;

    /// <summary>
    /// Required for torrents
    /// </summary>
    public string DownloadUrl { get; set; } = string.Empty;

    /// <summary>
    /// Is this release part of a group. I.e. several releases share one <see cref="ContentId"/>
    /// </summary>
    public bool IsGroupedRelease { get; set; }

    public int Seeders { get; set; }

    /// <summary>
    /// Human-readable size, only set by providers that have it
    /// </summary>
    public string? Size { get; set; }

    /// <summary>
    /// Page of the release on the provider
    /// </summary>
    public string? Url { get; set; }
}
