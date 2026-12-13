using System;
using System.Collections.Generic;
using Mnema.Common;
using Mnema.Models.Entities.Interfaces;
using Mnema.Models.Enums;

namespace Mnema.Models.DTOs.Scanner;

public class ImportCandidateDto: IDatabaseEntity
{
    public Guid Id { get; set; }

    public required string ExternalId { get; set; }
    public required ImportCandidateStatus Status { get; set; }
    public ImportMatchConfidence MatchConfidence { get; set; }

    public ImportFailureReason? FailureReason { get; set; }

    public Guid ImportRunId { get; set; }
    public Guid? MonitoredSeriesId { get; set; }

    /// <summary>
    /// Directory the series' directory lives in, relative to the global base dir. Becomes the BaseDir of the
    /// monitored series
    /// </summary>
    public string BaseDir { get; set; } = string.Empty;

    /// <summary>
    /// Name of the series' directory inside <c>BaseDir</c>. Becomes the directory overwrite of the
    /// monitored series if it differs from the title
    /// </summary>
    public string DirectoryName { get; set; } = string.Empty;

    public required string ParsedSeriesName { get; set; }
    public required int ParsedHardcoverId { get; set; }
    public required int ParsedMangaBakaId { get; set; }
    public required List<string> Files { get; set; }

    /// <summary>
    /// What the source knows about the series, see <see cref="Entities.Scanner.ImportCandidateKeys"/>
    /// </summary>
    public MetadataBag Metadata { get; set; } = new();
    public DateTime CreatedUtc { get; set; }
    public DateTime LastModifiedUtc { get; set; }
}
