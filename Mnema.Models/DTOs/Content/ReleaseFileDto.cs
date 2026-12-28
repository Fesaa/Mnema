using System.Collections.Generic;

namespace Mnema.Models.DTOs.Content;

public sealed record ReleaseFileDto
{
    public required string Path { get; init; }
    public required string FileName { get; init; }
    public long Size { get; init; }
    public string Volume { get; init; } = string.Empty;
    public string Chapter { get; init; } = string.Empty;
    public int Score { get; init; }
    public bool IsUpgrade { get; init; }
    public string Claim { get; init; } = string.Empty;
}

public sealed record OpenedReleaseDto
{
    public required FeedRelease Release { get; init; }
    public required List<ReleaseFileDto> Files { get; init; }
}

public sealed record OpenedReleasesDto(List<OpenedReleaseDto> Releases, int Failed)
{
    public bool HasMore { get; init; }
}

public sealed record DownloadReleaseDto
{
    public required FeedRelease Release { get; init; }
    public required List<string> Paths { get; init; }
}
