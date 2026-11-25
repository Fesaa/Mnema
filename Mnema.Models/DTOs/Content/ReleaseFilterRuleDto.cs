using System;
using Mnema.Models.Entities.Interfaces;
using Mnema.Models.Enums;

namespace Mnema.Models.DTOs.Content;

public class ReleaseFilterRuleDto : IDatabaseEntity
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public ReleaseFilterField Field { get; set; }
    public ReleaseFilterOperator Operator { get; set; }
    public string Value { get; set; } = string.Empty;
    public ReleaseFilterAction Action { get; set; }
    public int Score { get; set; }
    public int Order { get; set; }
    public bool Enabled { get; set; }
    public Provider? Provider { get; set; }
    public DateTime CreatedUtc { get; set; }
    public DateTime LastModifiedUtc { get; set; }
}

/// <summary>
///     Partial update for PATCH, only set fields are applied
/// </summary>
public sealed record ReleaseFilterRulePatchDto
{
    public string? Name { get; init; }
    public ReleaseFilterField? Field { get; init; }
    public ReleaseFilterOperator? Operator { get; init; }
    public string? Value { get; init; }
    public ReleaseFilterAction? Action { get; init; }
    public int? Score { get; init; }
    public int? Order { get; init; }
    public bool? Enabled { get; init; }
    public Provider? Provider { get; init; }
    public bool ClearProvider { get; init; }
}
