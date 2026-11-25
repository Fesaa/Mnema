using System;
using Microsoft.EntityFrameworkCore;
using Mnema.API.Repositories;
using Mnema.Common;
using Mnema.Models.Entities.Interfaces;
using Mnema.Models.Enums;

namespace Mnema.Models.Entities.Content;

public enum ReleaseType { Processed, Imported }

[Index(nameof(Type))]
[Index(nameof(Type), nameof(ReleaseId), IsUnique = true)]
public class ContentRelease: IEntityDate, IDatabaseEntity
{
    /// <summary>
    /// The id in the database, not required when loading from a provider
    /// </summary>
    public Guid Id { get; set; }

    public ReleaseType Type { get; set; } = ReleaseType.Processed;

    public required Provider Provider { get; set; }

    /// <summary>
    /// The id that uniquely defines this content release (I.e. chapter id). Used to match duplicates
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
    /// Is this release part of a group. I.e. <see cref="ReleaseId"/> is not unique
    /// </summary>
    public bool IsGroupedRelease { get; set; }

    /// <summary>
    ///     Extra provider specific data about the release (I.e. seeders for torrents),
    ///     see <see cref="ReleaseInfoKeys"/>
    /// </summary>
    [JsonColumn]
    public MetadataBag ProviderInfo { get; set; } = new();

    public DateTime CreatedUtc { get; set; }
    public DateTime LastModifiedUtc { get; set; }
}
