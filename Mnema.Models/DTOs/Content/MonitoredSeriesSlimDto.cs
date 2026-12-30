using System;
using System.Collections.Generic;
using Mnema.Common;
using Mnema.Models.Entities.Content;
using Mnema.Models.Enums;
using Mnema.Models.Publication;

namespace Mnema.Models.DTOs.Content;

public class MonitoredSeriesSlimDto: IMonitoredSeriesMetadata
{
    public Guid Id { get; set; }
    public string HardcoverId { get; set; }
    public string MangaBakaId { get; set; }
    public Provider Provider { get; set; }
    public string ExternalId { get; set; }
    public string Title { get; set; }
    public string TitleOverride { get; set; }
    public string BaseDir { get; set; }
    public ContentFormat ContentFormat { get; set; }
    public string? MangaBakaCollectionId { get; set; }
    public Format Format { get; set; }
    public Guid? ReleaseProfileId { get; set; }
    public List<SearchTitle> SearchTitles { get; set; }
    public MetadataBag Metadata { get; set; }
    public List<MonitoredChapterSlimDto> Chapters { get; set; }
    public List<RawFile> UnMatchedChapters { get; set; } = [];
}

public class MonitoredChapterSlimDto: IHasMonitoredStatus
{
    public string ExternalId { get; set; }
    public MonitoredChapterStatus Status { get; set; }
    public string VolumeMarker { get; set; }
    public string ChapterMarker { get; set; }
    public string? FilePath { get; set; }
    public CurrentFile? CurrentFile { get; set; }
}

public class CurrentFile: IHasPositionMarkers
{
    public required string FileName { get; set; }
    public required string ReleaseTitle { get; set; }
    public long FileSize { get; set; }
    public required string VolumeMarker { get; set; }
    public required string ChapterMarker { get; set; }
}
