using System;
using Mnema.Common;
using Mnema.Models.Entities.Content;
using Mnema.Models.Entities.Interfaces;
using Mnema.Models.GenericForms;

namespace Mnema.Models.DTOs.Content;

public class IntegrationDto: IDatabaseEntity
{
    public Guid Id { get; set; }
    [FormField(ForceSingle = true), FormRequired]
    public string Name { get; set; }
    [SelectField("pipes.integration-type-pipe", Hidden = true)]
    public IntegrationType Type { get; set; }
    public bool IsFailed { get; set; }
    public DateTime? FailedAt { get; set; }
    public string? FailedMessage { get; set; }
    public MetadataBag Metadata { get; set; }
}
