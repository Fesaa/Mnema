using System;
using System.Collections.Generic;
using Mnema.Models.Entities.Interfaces;
using Mnema.Models.Enums;

namespace Mnema.Models.DTOs.Scanner;

public class ImportRunDto: IDatabaseEntity
{
    public Guid Id { get; set; }

    public ImportSource Source { get; set; }
    public string? RootDir { get; set; }
    public Guid? IntegrationId { get; set; }
    public required ImportRunStatus Status { get; set; }

    public List<ImportCandidateDto> Results { get; set; }
    public List<ImportRunErrorDto> ImportRunErrors { get; set; }

    public DateTime StartedUtc { get; set; }
    public DateTime? FinishedUtc { get; set; }
    public DateTime CreatedUtc { get; set; }
    public DateTime LastModifiedUtc { get; set; }
}
