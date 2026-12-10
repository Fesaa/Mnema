using System;
using System.Collections.Generic;
using Mnema.Common;
using Mnema.Models.Entities.Attributes;
using Mnema.Models.Entities.Content;
using Mnema.Models.Entities.Interfaces;
using Mnema.Models.Enums;

namespace Mnema.Models.Entities.Scanner;

public class ImportScan: IDatabaseEntity, IEntityDate
{
    public Guid Id { get; set; }

    public ImportScanSource Source { get; set; }

    /// <summary>
    /// Directory that was scanned. Only for <see cref="ImportScanSource.Directory"/>
    /// </summary>
    public string? RootDir { get; set; }

    /// <summary>
    /// Integration that was read. Only for <see cref="ImportScanSource.Integration"/>. Becomes null if the
    /// integration is removed
    /// </summary>
    public Guid? IntegrationId { get; set; }
    public Integration? Integration { get; set; }

    /// <summary>
    /// Source specific options the scan was started with (i.e. selected libraries)
    /// </summary>
    [JsonColumn]
    public MetadataBag Metadata { get; set; } = new();

    public required ImportScanStatus Status { get; set; }

    public List<ImportScanResult> Results { get; set; }
    public List<ImportError> ImportErrors { get; set; }

    public DateTime StartedUtc { get; set; }
    public DateTime? FinishedUtc { get; set; }
    public DateTime CreatedUtc { get; set; }
    public DateTime LastModifiedUtc { get; set; }
}
