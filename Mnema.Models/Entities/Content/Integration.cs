using System;
using Microsoft.EntityFrameworkCore;
using Mnema.Common;
using Mnema.Models.Entities.Attributes;
using Mnema.Models.Entities.Interfaces;

namespace Mnema.Models.Entities.Content;

[Index(nameof(Type), IsUnique = true)]
public class Integration: IDatabaseEntity
{
    public Guid Id { get; set; }
    public string Name { get; set; }
    public IntegrationType Type { get; set; }
    public bool IsFailed { get; set; }
    public DateTime? FailedAt { get; set; }
    public string? FailedMessage { get; set; }

    [JsonColumn]
    [ProtectedColumn]
    public MetadataBag Metadata { get; set; }
}

public enum IntegrationType
{
    QBittorrent,
    [Obsolete("Use Provider.Madokami")]
    Madokami,
    Kavita,
}
