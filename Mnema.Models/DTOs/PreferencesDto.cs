using System.Collections.Generic;
using Mnema.Models.Entities;
using Mnema.Models.Entities.User;
using Mnema.Models.Enums;
using Mnema.Models.GenericForms;

namespace Mnema.Models.DTOs;

[Form("settings.preferences")]
public class PreferencesDto
{
    [FormField(Group = "general", ForceSingle = true, DefaultValue = NamingFormats.Chapter, WikiLink = WikiLinks.NamingFormatDocumentation)]
    [FormRequired, FormServerValidation("Preferences/valid-chapter-format")]
    public required string ChapterFileFormat { get; set; }

    [FormField(Group = "general", ForceSingle = true, DefaultValue = NamingFormats.OneShot, WikiLink = WikiLinks.NamingFormatDocumentation)]
    [FormRequired, FormServerValidation("Preferences/valid-one-shot-format")]
    public required string OneShotFileFormat { get; set; }

    [FormField(Group = "general", ForceSingle = true, DefaultValue = NamingFormats.Book, WikiLink = WikiLinks.NamingFormatDocumentation)]
    [FormRequired, FormServerValidation("Preferences/valid-book-format")]
    public required string BookFileFormat { get; set; }

    [SelectField("pipes.image-format-pipe", Group = "general")]
    public required ImageFormat ImageFormat { get; set; }

    [SelectField("pipes.cover-fallback-method-pipe", Group = "general")]
    public required CoverFallbackMethod CoverFallbackMethod { get; set; }

    [FormField(Group = "general")]
    public required bool PinSubscriptionTitles { get; set; }

    [FormField(Group = "general")]
    public required bool ForceChapterOneCover { get; set; }

    [SelectField("pipes.image-fallback-style-pipe", Group = "general", ForceSingle = true, Component = FormComponents.ImageFallbackStyle)]
    [FormNotEmpty]
    public required IList<ImageFallbackStyle> ImageFallbackStyles { get; set; }

    [FormField(Group = "tags", ForceSingle = true)]
    public required IList<string> BlackListedTags { get; set; }

    [FormField(Group = "tags", ForceSingle = true)]
    public required IList<string> WhiteListedTags { get; set; }

    [ArrayField(Group = "mappings")]
    public required IList<AgeRatingMappingDto> AgeRatingMappings { get; set; }

    [ArrayField(Group = "mappings", Inline = true)]
    public required IList<MetadataFieldMappingDto> MetadataFieldMappings { get; set; }

    [ArrayField(Group = "mappings", Inline = true, WikiLink = WikiLinks.MetadataProvidersMangaBaka)]
    public required IList<LinkFilter> LinkFilters { get; set; }
}
