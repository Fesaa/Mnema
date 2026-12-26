using System;
using System.Collections.Generic;
using System.Linq;
using Mnema.Models.Enums;

namespace Mnema.Models.DTOs.Content;

public sealed record DownloadInfo
{
    public required Provider Provider { get; init; }
    public required string Id { get; init; }
    public required ContentState ContentState { get; init; }
    public required string Name { get; init; }
    public required string? Description { get; init; }
    public required string? ImageUrl { get; init; }
    public required string? RefUrl { get; init; }
    public required string Size { get; init; }
    public required string ReDownloadSize { get; init; }
    public required string TotalSize { get; init; }
    public required bool Downloading { get; init; }
    public required double Progress { get; init; }
    public required double Estimated { get; init; }
    public required SpeedType SpeedType { get; init; }
    public required double Speed { get; init; }
    public required string DownloadDir { get; init; }
    public required Guid? MonitoredSeriesId { get; init; }
    public required IReadOnlyList<ContentAction> AllowedActions { get; init; }
    public DownloadProblems? Problems { get; init; }
}

public sealed record DownloadProblems(int Downloaded, int Total, IReadOnlyList<ChapterProblem> Chapters)
{
    public string ToMessage()
    {
        return $"{Downloaded} of {Total} chapters downloaded. Failed:\n{string.Join('\n', Chapters.Select(c => $"- {c.Name}: {c.Error}"))}";
    }
}

public sealed record ChapterProblem(string ChapterId, string Name, string Error);

public enum SpeedType
{
    Bytes = 0,
    Volumes = 1,
    Images = 2
}
