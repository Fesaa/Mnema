namespace Mnema.Models.DTOs;

/// <summary>
/// Whether the metadata providers can currently be searched
/// </summary>
public sealed record MetadataStatusDto
{
    /// <summary>
    /// False while the Mangabaka database is missing, downloading, or being re-indexed
    /// </summary>
    public required bool MangabakaReady { get; init; }

    /// <summary>
    /// False when no Hardcover token is configured
    /// </summary>
    public required bool HardcoverConfigured { get; init; }
}
