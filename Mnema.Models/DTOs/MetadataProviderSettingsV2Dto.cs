using System;
using System.Text.Json.Serialization;
using Mnema.Common;
using Mnema.Models.Entities.Interfaces;
using Mnema.Models.Enums;
using Mnema.Models.GenericForms;

namespace Mnema.Models.DTOs;

[Form("settings.metadata-provider")]
public class MetadataProviderSettingsV2Dto: IDatabaseEntity
{
    public Guid Id { get; set; }

    public MetadataProvider MetadataProvider { get; set; }

    [FormField(Hidden = true)]
    public int Priority { get; set; }

    [FormField(Group = "general")]
    public bool Enabled { get; set; }

    [FormField(Group = "series")]
    public bool SeriesTitle { get; set; }

    [FormField(Group = "series")]
    public bool SeriesSummary { get; set; }

    [FormField(Group = "series")]
    public bool SeriesLocalizedName { get; set; }

    [FormField(Group = "series")]
    public bool SeriesCoverUrl { get; set; }

    [FormField(Group = "series")]
    public bool SeriesPublicationStatus { get; set; }

    [FormField(Group = "series")]
    public bool SeriesAgeRating { get; set; }

    [FormField(Group = "series")]
    public bool SeriesYear { get; set; }

    [FormField(Group = "series")]
    public bool SeriesTags { get; set; }

    [FormField(Group = "series")]
    public bool SeriesPeople { get; set; }

    [FormField(Group = "series")]
    public bool SeriesLinks { get; set; }

    [FormField(Group = "chapters")]
    public bool Chapters { get; set; }

    [FormField(Group = "chapters")]
    public bool ChapterTitle { get; set; }

    [FormField(Group = "chapters")]
    public bool ChapterSummary { get; set; }

    [FormField(Group = "chapters")]
    public bool ChapterReleaseDate { get; set; }

    [FormField(Group = "chapters")]
    public bool ChapterPeople { get; set; }

    [FormField(Group = "chapters")]
    public bool ChapterTags { get; set; }

    [FormField(Group = "chapters")]
    public bool ChapterCoverUrl { get; set; }

    [JsonPropertyName("metadata")]
    public MetadataBag MetadataProviderSpecific { get; set; }
}
