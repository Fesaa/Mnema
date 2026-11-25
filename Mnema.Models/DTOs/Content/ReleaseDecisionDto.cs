using System;
using Mnema.Models.Entities.Interfaces;
using Mnema.Models.Enums;

namespace Mnema.Models.DTOs.Content;

public class ReleaseDecisionDto : IDatabaseEntity
{
    public Guid Id { get; set; }
    public Provider Provider { get; set; }
    public string ReleaseId { get; set; } = string.Empty;
    public ReleaseDecisionStatus Status { get; set; }
    public int Score { get; set; }
    public string Reason { get; set; } = string.Empty;
    public Guid? RuleId { get; set; }
    public DateTime CreatedUtc { get; set; }
}
