using System;
using Mnema.Common;
using Mnema.Models.Entities.Content;
using Mnema.Models.Entities.Interfaces;

namespace Mnema.Models.DTOs.Content;

public class IntegrationDto: IDatabaseEntity
{
    public Guid Id { get; set; }
    public IntegrationType Type { get; set; }
    public string Name { get; set; }
    public bool IsFailed { get; set; }
    public DateTime? FailedAt { get; set; }
    public MetadataBag Metadata { get; set; }
}
