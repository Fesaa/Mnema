using System;
using Microsoft.EntityFrameworkCore;
using Mnema.Models.Entities.Interfaces;
using Mnema.Models.Enums;

namespace Mnema.Models.Entities.Content;

[Index(nameof(Provider), nameof(ReleaseId))]
public class ReleaseDecision : IEntityDate, IDatabaseEntity
{
    public Guid Id { get; set; }

    public required Provider Provider { get; set; }

    /// <summary>
    ///     The provider side release id (I.e. infoHash for torrents)
    /// </summary>
    public required string ReleaseId { get; set; }

    public ReleaseDecisionStatus Status { get; set; }

    /// <summary>
    ///     The accumulated score at the moment of the decision
    /// </summary>
    public int Score { get; set; }

    /// <summary>
    ///     Plain language reason, I.e. which rule rejected the release or why it was not selected
    /// </summary>
    public string Reason { get; set; } = string.Empty;

    /// <summary>
    ///     The rule that caused a rejection, if any
    /// </summary>
    public Guid? RuleId { get; set; }

    public DateTime CreatedUtc { get; set; }
    public DateTime LastModifiedUtc { get; set; }
}
