using System;
using System.Collections.Generic;
using Mnema.Common;
using Mnema.Models.Entities.Attributes;
using Mnema.Models.Entities.Content;
using Mnema.Models.Entities.Interfaces;
using Mnema.Models.Enums;

namespace Mnema.Models.Entities.Scanner;

public class ImportCandidate: IDatabaseEntity, IEntityDate
{
    public Guid Id { get; set; }

    public Guid ImportRunId { get; set; }
    public ImportRun ImportRun { get; set; }

    /// <summary>
    /// Identifies the series in the source. The directory for directory scans, the series id for integrations.
    /// </summary>
    public required string ExternalId { get; set; }
    public required ImportCandidateStatus Status { get; set; }
    public ImportMatchConfidence MatchConfidence { get; set; }

    public ImportFailureReason? FailureReason { get; set; }

    [Obsolete("Not used anymore, results are ordered by LastModifiedUtc")]
    public int QueuePosition { get; set; }

    public Guid? MonitoredSeriesId { get; set; }
    public MonitoredSeries? MonitoredSeries { get; set; }

    /// <summary>
    /// Directory the series' directory lives in, relative to the global base dir. Becomes the BaseDir of the
    /// monitored series
    /// </summary>
    public string BaseDir { get; set; } = string.Empty;

    /// <summary>
    /// Name of the series' directory inside <see cref="BaseDir"/>. Becomes the directory overwrite of the
    /// monitored series if it differs from the title
    /// </summary>
    public string DirectoryName { get; set; } = string.Empty;

    public required string ParsedSeriesName { get; set; }
    public required int ParsedHardcoverId { get; set; }
    public required int ParsedMangaBakaId { get; set; }

    /// <summary>
    /// Files found for the series. Empty for sources that don't expose files
    /// </summary>
    public required List<string> Files { get; set; }

    /// <summary>
    /// Source specific details of the series (i.e. where Kavita has the series)
    /// </summary>
    [JsonColumn]
    public MetadataBag Metadata { get; set; } = new();

    public DateTime CreatedUtc { get; set; }
    public DateTime LastModifiedUtc { get; set; }
}
