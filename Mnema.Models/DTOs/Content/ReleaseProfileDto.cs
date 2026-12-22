using System;
using System.Collections.Generic;
using Mnema.Models.Entities.Content;
using Mnema.Models.Entities.Interfaces;
using Mnema.Models.Enums;

namespace Mnema.Models.DTOs.Content;

public class ReleaseProfileDto: IDatabaseEntity
{
    public Guid Id { get; set; }
    public required string Name { get; set; }
    /// <inheritdoc cref="ReleaseProfile.IsDefault" />
    public bool IsDefault { get; set; }
    /// <inheritdoc cref="ReleaseProfile.MinimumScore" />
    public int MinimumScore { get; set; }
    public bool UpgradesEnabled { get; set; }
    /// <inheritdoc cref="ReleaseProfile.UpgradeUntilScore" />
    public int UpgradeUntilScore { get; set; }
    public List<ReleaseRule> Rules { get; set; } = [];
}

public class TestReleaseProfileDto
{
    public required ReleaseProfileDto Profile { get; set; }
    public string FileName { get; set; } = string.Empty;
    public string ReleaseTitle { get; set; } = string.Empty;
    /// <summary>
    /// In bytes
    /// </summary>
    public long FileSize { get; set; }
}

public class ReleaseProfileTestResultDto
{
    public required IReadOnlyList<string> Groups { get; set; }
    public ReleaseSource Source { get; set; }
    public required List<ReleaseRule> MatchedRules { get; set; }
    public int Score { get; set; }
    public ReleaseVerdict Verdict { get; set; }
}

public enum ReleaseVerdict
{
    Accepted = 0,
    Rejected = 1,
    BelowMinimum = 2,
}
