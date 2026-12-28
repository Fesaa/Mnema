using System;
using System.Collections.Generic;
using Mnema.Common;
using Mnema.Models.Entities.Content;
using Mnema.Models.Enums;
using Mnema.Models.GenericForms;

namespace Mnema.Models.DTOs.Content;

[Form("series.edit-modal")]
public class CreateOrUpdateMonitoredSeriesDto
{
    public Guid Id { get; set; } = Guid.Empty;

    [FormField, FormRequired]
    public required string Title { get; set; }

    [FormField(Key = "title_override")]
    public string TitleOverride { get; set; }

    [MultiTextField(Key = "valid-titles", ForceSingle = true)]
    public List<string> ValidTitles { get; set; } = [];

    [DirectoryField(Key = "base-dir"), FormRequired]
    public required string BaseDir { get; set; }

    [SelectField("pipes.provider-name-pipe")]
    public Provider Provider { get; set; }

    [SelectField("pipes.format-pipe")]
    public Format Format { get; set; }
    [SelectField("pipes.content-format-pipe")]
    public ContentFormat ContentFormat { get; set; }
    /// <inheritdoc cref="MonitoredSeries.ReleaseProfileId" />
    public Guid? ReleaseProfileId { get; set; }

    [FormField(Key = "hardcover_series_id")]
    public string HardcoverId { get; set; }
    [FormField(Key = "manga_baka_id")]
    public string MangaBakaId { get; set; }
    public string? MangaBakaCollectionId { get; set; }
    /// <inheritdoc cref="MonitoredSeries.ExternalId" />
    [FormField(Key = "external_id")]
    public string ExternalId { get; set; }
    /// <inheritdoc cref="MonitoredSeries.Metadata" />
    public MetadataBag Metadata { get; set; }

    /// <summary>
    /// Only used when creating the series
    /// </summary>
    public bool SearchForMissing { get; set; }

}
