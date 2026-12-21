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
    public List<SearchTitle> SearchTitles { get; set; }
    public MetadataBag Metadata { get; set; }
    public List<MonitoredChapterSlimDto> Chapters { get; set; }
}

public class MonitoredChapterSlimDto: IHasPositionMarkers
{
    public string ExternalId { get; set; }
    public MonitoredChapterStatus Status { get; set; }
    public string VolumeMarker { get; set; }
    public string ChapterMarker { get; set; }
}
