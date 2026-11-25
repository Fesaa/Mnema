using System;
using Microsoft.EntityFrameworkCore;
using Mnema.Models.Entities.Interfaces;
using Mnema.Models.Enums;

namespace Mnema.Models.Entities.Content;

[Index(nameof(Provider), nameof(Enabled))]
public class ReleaseFilterRule : IEntityDate, IDatabaseEntity
{
    public Guid Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public ReleaseFilterField Field { get; set; }
    public ReleaseFilterOperator Operator { get; set; }
    public string Value { get; set; } = string.Empty;
    public ReleaseFilterAction Action { get; set; }

    /// <summary>
    ///     Points added (or removed, when negative) when this is a <see cref="ReleaseFilterAction.Score"/> rule
    /// </summary>
    public int Score { get; set; }

    public int Order { get; set; }
    public bool Enabled { get; set; } = true;

    public Provider? Provider { get; set; }

    public DateTime CreatedUtc { get; set; }
    public DateTime LastModifiedUtc { get; set; }
}
