using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Mnema.API.Auth;
using Mnema.API.Connections;
using Mnema.API.Content.Scanning;
using Mnema.API.Data;
using Mnema.API.Localization;
using Mnema.API.Monitoring;
using Mnema.API.Pages;
using Mnema.API.Settings;
using Mnema.Models.DTOs;
using Mnema.Models.DTOs.Content;
using Mnema.Models.DTOs.UI;
using Mnema.Models.Entities;
using Mnema.Models.Entities.Content;
using Mnema.Models.Enums;
using Mnema.Models.GenericForms;
using Mnema.Models.Internal;
using Mnema.Server.Configuration;

namespace Mnema.Server.Controllers;

public class FormController(
    IProviderSettingsService providerSettingsService,
    IServiceScopeFactory scopeFactory,
    IConnectionService connectionService,
    IIntegrationService integrationService,
    IImportRunService importRunService,
    IMonitoredSeriesService monitoredSeriesService,
    IAuthKeyService authKeyService,
    IPagesService pagesService,
    ILocalizationService localizationService): BaseApiController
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

        return Ok(FormGenerator.For<MetadataProviderSettingsV2Dto>()
            .Append(specificFormControls.Select(c => c with { GroupKey = "provider" }))
            .Build());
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
        return Ok(FormGenerator.For<PreferencesDto>().Build());
    }

    [HttpGet("server-settings")]
    [Authorize(Roles.ManageSettings)]
    public ActionResult<FormDefinition> GetServerSettingsForm()
    {
        return Ok(FormGenerator.For<UpdateServerSettingsDto>()
            .Options(s => s.Language, localizationService.Languages
                .Select(l => new SelectOption<string>(l.Name, l.Code) { Literal = true }))
            .Build());
    }

    [HttpGet("edit-file-metadata")]
    [Authorize(Roles.Subscriptions)]
    public ActionResult<FormDefinition> GetFileMetadataForm()
    {
        return Ok(FormGenerator.For<FileMetadataDto>().Build());
    }

    [HttpGet("monitored-series")]
    [Authorize(Roles.Subscriptions)]
    public ActionResult<FormDefinition> GetMonitoredSeriesForm()
    {
        return Ok(monitoredSeriesService.GetForm());
    }

    [HttpGet("monitored-series-metadata")]
    [Authorize(Roles.Subscriptions)]
    public async Task<ActionResult<FormDefinition>> GetMonitoredSeriesMetadataForm([FromQuery] Provider provider)
    {
        return Ok(await monitoredSeriesService.GetMetadataForm(provider, HttpContext.RequestAborted));
    }

    [HttpGet("connection")]
    [Authorize(Roles.ManageExternalConnections)]
    public async Task<ActionResult<FormDefinition>> GetConnectionForm([FromQuery] ConnectionType type)
    {
        return Ok(await connectionService.GetForm(type, HttpContext.RequestAborted));
    }

    [HttpGet("integration")]
    public async Task<ActionResult<FormDefinition>> GetIntegrationForm([FromQuery] IntegrationType type)
    {
        return Ok(await integrationService.GetFormDefinitionForType(type, HttpContext.RequestAborted));
    }

    [HttpGet("integration-import")]
    [Authorize(Roles.ImportRuns)]
    public async Task<ActionResult<FormDefinition>> GetIntegrationImportForm([FromQuery] IntegrationType type)
    {
        return Ok(await importRunService.GetImportForm(type, HttpContext.RequestAborted));
    }

    [HttpGet("auth-key")]
    public ActionResult<FormDefinition> GetAuthKeyForm()
    {
        return Ok(authKeyService.GetAuthKeyForm(User));
    }

    [HttpGet("download")]
    public ActionResult<FormDefinition> GetDownloadForm()
    {
        return Ok(FormGenerator.For<DownloadRequestDto>().Build());
    }

    [HttpGet("download-metadata")]
    [ResponseCache(CacheProfileName = CacheProfiles.OneHour, VaryByQueryKeys = ["provider"])]
    public async Task<ActionResult<List<FormFieldDefinition>>> GetDownloadMetadata([FromQuery] Provider provider)
    {
        return Ok(await pagesService.GetDownloadMetadata(provider, HttpContext.RequestAborted));
    }

}
