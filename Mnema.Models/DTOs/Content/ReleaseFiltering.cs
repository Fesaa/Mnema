using System;
using System.Collections.Generic;
using Mnema.Common;
using Mnema.Models.Enums;

namespace Mnema.Models.DTOs.Content;

/// <summary>
///     Well known keys in <see cref="Mnema.Models.Entities.Content.ContentRelease.ProviderInfo"/>
/// </summary>
public static class ReleaseInfoKeys
{
    public static readonly IMetadataKey<string> Description = MetadataKeys.String("description");
    public static readonly IMetadataKey<string> Category = MetadataKeys.String("category");
    /// <summary>Size in bytes, stored as string as it can exceed int range</summary>
    public static readonly IMetadataKey<string> SizeBytes = MetadataKeys.String("sizeBytes");
    public static readonly IMetadataKey<int?> Seeders = MetadataKeys.OptionalInt("seeders");
    public static readonly IMetadataKey<int?> Leechers = MetadataKeys.OptionalInt("leechers");
    public static readonly IMetadataKey<bool> Trusted = MetadataKeys.Bool("trusted");
    public static readonly IMetadataKey<bool> Remake = MetadataKeys.Bool("remake");
}

/// <summary>
///     Everything a release filter rule can be evaluated against
/// </summary>
public sealed record ReleaseContext
{
    public required Provider Provider { get; init; }
    public required string Title { get; init; }
    public string Description { get; init; } = string.Empty;
    public string Category { get; init; } = string.Empty;
    public long? SizeBytes { get; init; }
    public int? Seeders { get; init; }
    public int? Leechers { get; init; }
    public double? AgeHours { get; init; }
    public bool? Trusted { get; init; }
    public DateTime ReleaseDateUtc { get; init; }
}

/// <summary>
///     The outcome of running the filter pipeline for a single release
/// </summary>
public sealed record ReleaseEvaluation(bool Rejected, string? Reason, int Score, Guid? RejectedByRuleId);

public sealed record ReleaseFilterFieldInfo(
    ReleaseFilterField Field,
    ReleaseFilterFieldType Type,
    IReadOnlyList<ReleaseFilterOperator> Operators);
