using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Mnema.API.Auth;
using Mnema.API.Data;
using Mnema.API.Localization;
using Mnema.API.Metadata;
using Mnema.API.Settings;
using Mnema.Common.Exceptions;
using Mnema.Models.DTOs;
using Mnema.Models.DTOs.UI;
using Mnema.Models.Entities;
using Mnema.Models.Enums;
using Mnema.Models.Internal;
using Mnema.Server.Extensions;
using Mnema.Server.Middleware;

namespace Mnema.Server.Controllers;

public class SettingsController(
    ILogger<SettingsController> logger, ISettingsService settingsService,
    IUnitOfWork unitOfWork, IPasswordService passwordService,
    IAuthenticationSchemeProvider authenticationSchemeProvider,
    IMangabakaMetadataService mangabakaMetadataService,
    ILocalizationService localizationService
    ) : BaseApiController
{
    [HttpGet]
    public async Task<ActionResult<ServerSettingsDto>> GetSettings()
    {
        var dto = await settingsService.GetSettingsAsync(HttpContext.RequestAborted);

        return Ok(dto);
    }

    [HttpPost]
    [Authorize(Roles.ManageSettings)]
    public async Task<ActionResult<ServerSettingsDto>> UpdateSettings([FromBody] UpdateServerSettingsDto dto)
    {
        await settingsService.SaveSettingsAsync(dto, HttpContext.RequestAborted);

        var settings = await settingsService.GetSettingsAsync(HttpContext.RequestAborted);
        return Ok(settings);
    }

    [Authorize(Roles.ManageSettings)]
    [HttpGet("metadata-provider-settings")]
    public async Task<ActionResult<MetadataProviderSettingsV2Dto>> GetMetadataProviderSettings(
        [FromQuery] MetadataProvider metadataProvider)
    {
        var settings = await unitOfWork.MetadataProviderSettingsRepository.GetMetadataProviderSettingsDto(metadataProvider, HttpContext.RequestAborted);

        return Ok(settings);
    }

    [Authorize(Roles.ManageSettings)]
    [HttpPost("metadata-provider-settings")]
    public async Task<ActionResult> UpdateMetadataProviderSettings([FromBody] MetadataProviderSettingsV2Dto dto)
    {
        var settings = await unitOfWork.MetadataProviderSettingsRepository.GetMetadataProviderSettings(dto.MetadataProvider, HttpContext.RequestAborted);

        settings.Enabled = dto.Enabled;

        settings.SeriesTitle = dto.SeriesTitle;
        settings.SeriesSummary = dto.SeriesSummary;
        settings.SeriesLocalizedName = dto.SeriesLocalizedName;
        settings.SeriesCoverUrl = dto.SeriesCoverUrl;
        settings.SeriesPublicationStatus = dto.SeriesPublicationStatus;
        settings.SeriesAgeRating = dto.SeriesAgeRating;
        settings.SeriesYear = dto.SeriesYear;
        settings.SeriesTags = dto.SeriesTags;
        settings.SeriesPeople = dto.SeriesPeople;
        settings.SeriesLinks = dto.SeriesLinks;

        settings.Chapters = dto.Chapters;
        settings.ChapterTitle = dto.ChapterTitle;
        settings.ChapterSummary = dto.ChapterSummary;
        settings.ChapterReleaseDate = dto.ChapterReleaseDate;
        settings.ChapterPeople = dto.ChapterPeople;
        settings.ChapterTags = dto.ChapterTags;
        settings.ChapterCoverUrl = dto.ChapterCoverUrl;

        settings.MetadataProviderSpecific = dto.MetadataProviderSpecific;

        await unitOfWork.CommitAsync(HttpContext.RequestAborted);

        return Ok();
    }

    [HttpPost("validate-link-filter")]
    public ActionResult IsLinkFilterValueValid([FromBody] FormFieldValidationRequestDto<string, LinkFilter> validationRequest)
    {
        if (validationRequest.GroupValue?.Type == LinkFilterType.Language)
        {
            var errors = mangabakaMetadataService.NativeLanguageFormatter.Validate(validationRequest.FormValue);
            if (errors.Count == 0) return Ok(null);

            return Ok(new
            {
                invalidFormat = errors
            });
        }

        return Ok(null);
    }

    [HttpPost("validate-language-format")]
    public ActionResult IsLanguageFormatValid([FromBody] FormFieldValidationRequestDto<List<string>> validationRequest)
    {
        foreach (var language in validationRequest.FormValue)
        {
            var errors = mangabakaMetadataService.NativeLanguageFormatter.Validate(language);
            if (errors.Count > 0)
            {
                return Ok(new
                {
                    invalidFormat = errors
                });
            }
        }

        return Ok(null);
    }

    [Authorize(Roles.ManageSettings)]
    [HttpPost("sort-metadata-providers")]
    public async Task<ActionResult> SortMetadataProviders([FromBody] MetadataProvider[] metadataProviders)
    {
        var allSettings = await unitOfWork.MetadataProviderSettingsRepository.GetAll();

        foreach (var setting in allSettings)
        {
            var index = metadataProviders.IndexOf(setting.MetadataProvider);
            if (index != -1)
            {
                setting.Priority = index;
                continue;
            }

            throw new BadRequestException("errors.settings.providers-missing");
        }

        await unitOfWork.CommitAsync(HttpContext.RequestAborted);

        return Ok();
    }

    [Authorize(Roles.ManageSettings)]
    [HttpGet("metadata-provider-order")]
    public async Task<ActionResult<List<MetadataProvider>>> GetMetadataProviderOrder()
    {
        return Ok(await unitOfWork.MetadataProviderSettingsRepository.GetOrder(HttpContext.RequestAborted));
    }

    [AllowAnonymous]
    [HttpGet("is-setup")]
    public async Task<bool> IsSetup()
    {
        var noAuthScheme = await authenticationSchemeProvider.GetSchemeAsync(NoAuthAuthenticationSchemeOptions.SchemeName);
        if (noAuthScheme != null) return true;

        var password = await settingsService.GetSettingAsync(ServerSettingKeys.Password, HttpContext.RequestAborted);
        return !string.IsNullOrEmpty(password);
    }

    [AllowAnonymous]
    [HttpGet("language")]
    public Task<string> GetLanguage()
    {
        return localizationService.GetLanguageAsync(HttpContext.RequestAborted);
    }

    [HttpGet("is-host-setup")]
    public async Task<bool> IsHostSetup()
    {
        var host = await settingsService.GetSettingAsync(ServerSettingKeys.Host, HttpContext.RequestAborted);
        return !string.IsNullOrEmpty(host);
    }

    [AllowAnonymous]
    [HttpGet("is-authenticated")]
    public bool IsAuthenticated()
    {
        return User.Identity?.IsAuthenticated ?? false;
    }

    [AllowAnonymous]
    [HttpPost("set-password")]
    public async Task<ActionResult> SetPassword()
    {
        var form = await HttpContext.Request.ReadFormAsync();
        if (!form.TryGetValue("password", out var passwordValues))
        {
            return BadRequest();
        }

        var password = passwordValues.FirstOrDefault();
        if (string.IsNullOrEmpty(password)) return BadRequest();

        var currentPassword = await settingsService.GetSettingAsync(ServerSettingKeys.Password, HttpContext.RequestAborted);
        if (!string.IsNullOrEmpty(currentPassword)) return BadRequest();

        await settingsService.SetSettingAsync(
            ServerSettingKeys.Password, passwordService.HashPassword(password), HttpContext.RequestAborted);

        await HttpContext.SignInWithAllRolesAsync();

        return Redirect("/");
    }
}
