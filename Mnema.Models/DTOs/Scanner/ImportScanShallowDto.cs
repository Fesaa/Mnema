using System;
using Mnema.Common;
using Mnema.Models.Entities.Content;
using Mnema.Models.Entities.Interfaces;
using Mnema.Models.Enums;

namespace Mnema.Models.DTOs.Scanner;

public class ImportScanShallowDto : IDatabaseEntity
{
    public Guid Id { get; set; }
    public ImportScanSource Source { get; set; }
    public string? RootDir { get; set; }
    public Guid? IntegrationId { get; set; }
    public IntegrationType? IntegrationType { get; set; }
    public required ImportScanStatus Status { get; set; }

    public MetadataBag Metadata { get; set; } = new();

    public int ResultCount { get; set; }
    public int QueuedCount { get; set; }
    public int ImportedCount { get; set; }
    public int RejectedCount { get; set; }
    public int SkippedCount { get; set; }
    public int ImportErrorCount { get; set; }

    public DateTime StartedUtc { get; set; }
    public DateTime? FinishedUtc { get; set; }
    public DateTime CreatedUtc { get; set; }
    public DateTime LastModifiedUtc { get; set; }
}
