using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Mnema.API.Settings;
using Mnema.Models.DTOs;
using Mnema.Models.DTOs.Content;
using Mnema.Models.DTOs.UI;
using Mnema.Models.Enums;
using Mnema.Models.GenericForms;
using Mnema.Models.Internal;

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
        return Ok(FormGenerator.For<UpdateServerSettingsDto>().Build());
    }

    [HttpGet("edit-file-metadata")]
    [Authorize(Roles.Subscriptions)]
    public ActionResult<FormDefinition> GetFileMetadataForm()
    {
        return Ok(FormGenerator.For<FileMetadataDto>().Build());
    }

}
