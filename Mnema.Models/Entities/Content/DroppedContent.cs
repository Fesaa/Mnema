using System;
using System.Collections.Generic;
using System.Linq;
using Mnema.Common;
using Mnema.Models.Entities.Attributes;
using Mnema.Models.Entities.Interfaces;

namespace Mnema.Models.Entities.Content;

public class DroppedContent: IDatabaseEntity
{
    public Guid Id { get; set; }

    public Guid? MonitoredSeriesId { get; set; }

    public bool AwaitingStart { get; set; }

    public string Title { get; set; } = string.Empty;
    public string Summary { get; set; } = string.Empty;
    public string BaseDir { get; set; } = string.Empty;
    public string? CoverUrl { get; set; }

    [JsonColumn]
    public MetadataBag Metadata { get; set; } = new();

    [JsonColumn]
    public List<DownloadFile> Files { get; set; }

    public long TotalFileSize => Files
        .Select(f => f.FileSize)
        .Sum();

}
