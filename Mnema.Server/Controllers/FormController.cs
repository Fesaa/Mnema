using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Mnema.API.Content.Parsing;
using Mnema.API.Settings;
using Mnema.Common.Extensions;
using Mnema.Models;
using Mnema.Models.DTOs;
using Mnema.Models.DTOs.Content;
using Mnema.Models.DTOs.UI;
using Mnema.Models.Entities;
using Mnema.Models.Entities.User;
using Mnema.Models.Enums;
using Mnema.Models.Internal;
using Mnema.Models.Publication;

namespace Mnema.Server.Controllers;

public class FormController(IProviderSettingsService providerSettingsService, IServiceScopeFactory scopeFactory): BaseApiController
{

    [Authorize(Roles.ManageSettings)]
    [HttpGet("metadata-provider-settings")]
    public async Task<ActionResult<FormDefinition>> GetMetadataProviderSettings([FromQuery] MetadataProvider metadataProvider)
    {
        using var scope = scopeFactory.CreateScope();
        var configurationService = scope.ServiceProvider.GetKeyedService<IConfigurationProvider>(metadataProvider);

        List<FormFieldDefinition> specificFormControls = [];
        if (configurationService is not null)
            specificFormControls = await configurationService.GetFormControls(HttpContext.RequestAborted);

        return Ok(new FormDefinition
        {
            Key = "settings.metadata-provider",
            Controls = [
                new IntegerFieldDefinition
                {
                    Field = nameof(MetadataProviderSettings.Priority).ToCamelCase(),
                    Hidden = true,
                },
                new SwitchFieldDefinition
                {
                    Field = nameof(MetadataProviderSettings.Enabled).ToCamelCase(),
                    GroupKey = "general",
                },
                new SwitchFieldDefinition
                {
                    Field = nameof(MetadataProviderSettings.SeriesTitle).ToCamelCase(),
                    GroupKey = "series",
                },
                new SwitchFieldDefinition
                {
                    Field = nameof(MetadataProviderSettings.SeriesSummary).ToCamelCase(),
                    GroupKey = "series",
                },
                new SwitchFieldDefinition
                {
                    Field = nameof(MetadataProviderSettings.SeriesLocalizedName).ToCamelCase(),
                    GroupKey = "series",
                },
                new SwitchFieldDefinition
                {
                    Field = nameof(MetadataProviderSettings.SeriesCoverUrl).ToCamelCase(),
                    GroupKey = "series",
                },
                new SwitchFieldDefinition
                {
                    Field = nameof(MetadataProviderSettings.SeriesPublicationStatus).ToCamelCase(),
                    GroupKey = "series",
                },
                new SwitchFieldDefinition
                {
                    Field = nameof(MetadataProviderSettings.SeriesAgeRating).ToCamelCase(),
                    GroupKey = "series",
                },
                new SwitchFieldDefinition
                {
                    Field = nameof(MetadataProviderSettings.SeriesYear).ToCamelCase(),
                    GroupKey = "series",
                },
                new SwitchFieldDefinition
                {
                    Field = nameof(MetadataProviderSettings.SeriesTags).ToCamelCase(),
                    GroupKey = "series",
                },
                new SwitchFieldDefinition
                {
                    Field = nameof(MetadataProviderSettings.SeriesPeople).ToCamelCase(),
                    GroupKey = "series",
                },
                new SwitchFieldDefinition
                {
                    Field = nameof(MetadataProviderSettings.SeriesLinks).ToCamelCase(),
                    GroupKey = "series",
                },
                new SwitchFieldDefinition
                {
                    Field = nameof(MetadataProviderSettings.Chapters).ToCamelCase(),
                    GroupKey = "chapters",
                },
                new SwitchFieldDefinition
                {
                    Field = nameof(MetadataProviderSettings.ChapterTitle).ToCamelCase(),
                    GroupKey = "chapters",
                },
                new SwitchFieldDefinition
                {
                    Field = nameof(MetadataProviderSettings.ChapterSummary).ToCamelCase(),
                    GroupKey = "chapters",
                },
                new SwitchFieldDefinition
                {
                    Field = nameof(MetadataProviderSettings.ChapterReleaseDate).ToCamelCase(),
                    GroupKey = "chapters",
                },
                new SwitchFieldDefinition
                {
                    Field = nameof(MetadataProviderSettings.ChapterPeople).ToCamelCase(),
                    GroupKey = "chapters",
                },
                new SwitchFieldDefinition
                {
                    Field = nameof(MetadataProviderSettings.ChapterTags).ToCamelCase(),
                    GroupKey = "chapters",
                },
                new SwitchFieldDefinition
                {
                    Field = nameof(MetadataProviderSettings.ChapterCoverUrl).ToCamelCase(),
                    GroupKey = "chapters",
                },
                ..specificFormControls.Select(c => c with { GroupKey = "provider" })
            ]
        });
    }

    [Authorize(Roles.ManageSettings)]
    [HttpGet("provider-settings")]
    public async Task<ActionResult<FormDefinition>> GetProviderSettingsForms([FromQuery] Provider provider)
    {
        return Ok(await providerSettingsService.GetSettingsForm(provider, HttpContext.RequestAborted));
    }

    [HttpGet("preferences")]
    [Authorize(Roles.ManageSettings)]
    public ActionResult<FormDefinition> GetPreferencesForm()
    {
        return Ok(new FormDefinition
        {
            Key = "settings.preferences",
            Controls =
            [
                new TextFieldDefinition
                {
                    Field = nameof(Preferences.ChapterFileFormat).ToCamelCase(),
                    GroupKey = "general",
                    DefaultValue = INamingService.DefaultChapterFormat,
                    ForceSingle = true,
                    Validators = new FormValidatorsBuilder()
                        .WithRequired()
                        .WithServerSideValidation("Preferences/valid-chapter-format")
                        .Build(),
                    WikiLink = WikiLinks.NamingFormatDocumentation,
                },
                new TextFieldDefinition
                {
                    Field = nameof(Preferences.OneShotFileFormat).ToCamelCase(),
                    GroupKey = "general",
                    DefaultValue = INamingService.DefaultOneShotFormat,
                    ForceSingle = true,
                    Validators = new FormValidatorsBuilder()
                        .WithRequired()
                        .WithServerSideValidation("Preferences/valid-one-shot-format")
                        .Build(),
                    WikiLink = WikiLinks.NamingFormatDocumentation,
                },
                new TextFieldDefinition
                {
                    Field = nameof(Preferences.BookFileFormat).ToCamelCase(),
                    GroupKey = "general",
                    DefaultValue = INamingService.DefaultBookFormat,
                    ForceSingle = true,
                    Validators = new FormValidatorsBuilder()
                        .WithRequired()
                        .WithServerSideValidation("Preferences/valid-book-format")
                        .Build(),
                    WikiLink = WikiLinks.NamingFormatDocumentation,
                },
                FormFieldDefinitions.EnumDropDown<ImageFormat>(
                    nameof(Preferences.ImageFormat).ToCamelCase(),
                    "pipes.image-format-pipe") with { GroupKey = "general" },
                FormFieldDefinitions.EnumDropDown<CoverFallbackMethod>(
                    nameof(Preferences.CoverFallbackMethod).ToCamelCase(),
                    "pipes.cover-fallback-method-pipe") with { GroupKey = "general" },
                new SwitchFieldDefinition
                {
                    Field = nameof(Preferences.PinSubscriptionTitles).ToCamelCase(),
                    GroupKey = "general",
                },
                new CommaSeparatedValuesFieldDefinition
                {
                    Field = nameof(Preferences.BlackListedTags).ToCamelCase(),
                    GroupKey = "tags",
                    ForceSingle = true,
                },
                new CommaSeparatedValuesFieldDefinition
                {
                    Field = nameof(Preferences.WhiteListedTags).ToCamelCase(),
                    GroupKey = "tags",
                    ForceSingle = true,
                },
                new ArrayFieldDefinition
                {
                    Field = nameof(Preferences.AgeRatingMappings).ToCamelCase(),
                    GroupKey = "mappings",
                    Controls =
                    [
                        new TextFieldDefinition
                        {
                            Field = nameof(AgeRatingMappingDto.Tag).ToCamelCase(),
                            Validators = FormValidatorsBuilder.Required,
                            HideText = true,
                        },
                        FormFieldDefinitions.EnumDropDown<AgeRating>(
                            nameof(AgeRatingMappingDto.AgeRating).ToCamelCase(),
                            "pipes.age-rating-pipe") with { HideText = true },
                    ],
                },
                new ArrayFieldDefinition
                {
                    Field = nameof(Preferences.MetadataFieldMappings).ToCamelCase(),
                    GroupKey = "mappings",
                    Inline = true,
                    Controls =
                    [
                        FormFieldDefinitions.EnumDropDown<MetadataFieldType>(
                            nameof(MetadataFieldMappingDto.SourceType).ToCamelCase(),
                            "pipes.metadata-field-type-pipe") with { HideText = true },
                        new TextFieldDefinition
                        {
                            Field = nameof(MetadataFieldMappingDto.SourceValue).ToCamelCase(),
                            Validators = FormValidatorsBuilder.Required,
                            HideText = true,
                        },
                        FormFieldDefinitions.EnumDropDown<MetadataFieldType>(
                            nameof(MetadataFieldMappingDto.DestinationType).ToCamelCase(),
                            "pipes.metadata-field-type-pipe") with { HideText = true },
                        new TextFieldDefinition
                        {
                            Field = nameof(MetadataFieldMappingDto.DestinationValue).ToCamelCase(),
                            Validators = FormValidatorsBuilder.Required,
                            HideText = true,
                        },
                        new SwitchFieldDefinition
                        {
                            Field = nameof(MetadataFieldMappingDto.ExcludeFromSource).ToCamelCase(),
                            Validators = FormValidatorsBuilder.Required,
                            HideText = true,
                        },
                    ],
                },
                new ArrayFieldDefinition
                {
                    Field = nameof(Preferences.LinkFilters).ToCamelCase(),
                    GroupKey = "mappings",
                    Inline = true,
                    WikiLink = WikiLinks.MetadataProvidersMangaBaka,
                    Controls = [
                        FormFieldDefinitions.EnumDropDown<LinkFilterMode>(nameof(LinkFilter.Mode).ToCamelCase(), "pipes.link-filter-mode-pipe") with
                        {
                            HideText = true,
                        },
                        FormFieldDefinitions.EnumDropDown<LinkFilterType>(nameof(LinkFilter.Type).ToCamelCase(), "pipes.link-filter-type-pipe") with
                        {
                            HideText = true,
                        },
                        new TextFieldDefinition
                        {
                            Field = nameof(LinkFilter.Value).ToCamelCase(),
                            Validators = new FormValidatorsBuilder()
                                .WithRequired()
                                .WithServerSideValidation("Settings/validate-link-filter")
                                .Build(),
                            HideText = true,
                        },
                    ]
                },
            ],
        });
    }

    [HttpGet("server-settings")]
    [Authorize(Roles.ManageSettings)]
    public ActionResult<FormDefinition> GetServerSettingsForm()
    {
        const string serverSettingsGeneralGroupKey = "general";

        return Ok(new FormDefinition
        {
            Key = "settings.server",
            Controls = [
                new TextFieldDefinition
                {
                    Field = nameof(UpdateServerSettingsDto.Host).ToCamelCase(),
                    GroupKey = serverSettingsGeneralGroupKey,
                },
                new TextFieldDefinition
                {
                    Field = nameof(UpdateServerSettingsDto.DownloadDir).ToCamelCase(),
                    GroupKey = serverSettingsGeneralGroupKey,
                },
                new IntegerFieldDefinition
                {
                    Field = nameof(UpdateServerSettingsDto.MaxConcurrentImages).ToCamelCase(),
                    Validators = new FormValidatorsBuilder()
                        .WithRequired()
                        .WithMin(1)
                        .WithMax(5)
                        .Build(),
                    GroupKey = serverSettingsGeneralGroupKey,
                },
                new IntegerFieldDefinition
                {
                    Field = nameof(UpdateServerSettingsDto.AutoDisableProviderAfter).ToCamelCase(),
                    Validators = new FormValidatorsBuilder()
                        .WithRequired()
                        .WithMin(0)
                        .Build(),
                    GroupKey = serverSettingsGeneralGroupKey,
                },
                new SwitchFieldDefinition
                {
                    Field = nameof(UpdateServerSettingsDto.ImageConversionLossless).ToCamelCase(),
                    Validators = FormValidatorsBuilder.Required,
                    GroupKey = serverSettingsGeneralGroupKey,
                },
                new IntegerFieldDefinition
                {
                    Field = nameof(UpdateServerSettingsDto.ImageConversionQuality).ToCamelCase(),
                    Validators = new FormValidatorsBuilder()
                        .WithRequired()
                        .WithMin(0)
                        .WithMax(100)
                        .Build(),
                    GroupKey = serverSettingsGeneralGroupKey,
                },
                new ArrayFieldDefinition
                {
                    Field = nameof(UpdateServerSettingsDto.SearchPresets).ToCamelCase(),
                    GroupKey = "search",
                    Inline = true,
                    Controls =
                    [
                        new TextFieldDefinition
                        {
                            Field = nameof(AutoSearchPreset.Name).ToCamelCase(),
                            Validators = FormValidatorsBuilder.Required,
                        },
                        new CommaSeparatedValuesFieldDefinition
                        {
                            Field = nameof(AutoSearchPreset.Titles).ToCamelCase(),
                            Validators = FormValidatorsBuilder.NotEmpty,
                        },
                    ],
                },
            ]
        });
    }

    [HttpGet("edit-file-metadata")]
    [Authorize(Roles.Subscriptions)]
    public ActionResult<FormDefinition> GetFileMetadataForm()
    {
        return Ok(new FormDefinition
        {
            Key = "series.edit-file-metadata",
            Controls = [
                new FormFieldRow
                {
                  Controls  = [
                      new TextFieldDefinition
                      {
                          Field = nameof(FileMetadataDto.Title).ToCamelCase(),
                      },
                      new TextFieldDefinition
                      {
                          Field = nameof(FileMetadataDto.Volume).ToCamelCase(),
                      },
                      new TextFieldDefinition
                      {
                          Field = nameof(FileMetadataDto.Chapter).ToCamelCase(),
                      },
                  ]
                },
                new FormFieldRow
                {
                    Controls = [
                        FormFieldDefinitions.EnumDropDown<AgeRating>(nameof(FileMetadataDto.AgeRating).ToCamelCase(), "pipes.age-rating-pipe"),
                        new TextFieldDefinition
                        {
                            Field = nameof(FileMetadataDto.Isbn).ToCamelCase(),
                        },
                        new IntegerFieldDefinition
                        {
                            Field = nameof(FileMetadataDto.Count).ToCamelCase(),
                        },
                    ]
                },
                new TextAreaFieldDefinition
                {
                    Field = nameof(FileMetadataDto.Summary).ToCamelCase(),
                    ForceSingle = true
                },
                new CommaSeparatedValuesFieldDefinition
                {
                    Field = nameof(FileMetadataDto.Tags).ToCamelCase(),
                },
                new CommaSeparatedValuesFieldDefinition
                {
                    Field = nameof(FileMetadataDto.Genres).ToCamelCase(),
                },
                new CommaSeparatedValuesFieldDefinition
                {
                    Field = nameof(FileMetadataDto.Writers).ToCamelCase(),
                },
                new CommaSeparatedValuesFieldDefinition
                {
                    Field = nameof(FileMetadataDto.Colorists).ToCamelCase(),
                },
                new CommaSeparatedValuesFieldDefinition
                {
                    Field = nameof(FileMetadataDto.Letterers).ToCamelCase(),
                },
                new CommaSeparatedValuesFieldDefinition
                {
                    Field = nameof(FileMetadataDto.Translators).ToCamelCase(),
                },
                new CommaSeparatedValuesFieldDefinition
                {
                    Field = nameof(FileMetadataDto.Publishers).ToCamelCase(),
                },
                new ArrayFieldDefinition
                {
                    Field = nameof(FileMetadataDto.WebLinks).ToCamelCase(),
                    Inline = true,
                    Controls = [
                        new TextFieldDefinition
                        {
                            Field = nameof(WebLink.Url).ToCamelCase(),
                            HideText = true,
                        }
                    ]
                }
            ]
        });
    }

}
