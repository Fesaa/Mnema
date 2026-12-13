using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Mnema.API.Connections;
using Mnema.API.Data;
using Mnema.API.Settings;
using Mnema.Common;
using Mnema.Models.DTOs;
using Mnema.Models.DTOs.Content;
using Mnema.Models.DTOs.UI;
using Mnema.Models.Entities.Content;

namespace Mnema.Server.Controllers;

public class IntegrationController(IUnitOfWork unitOfWork, IIntegrationService integrationService, IServiceScopeFactory scopeFactory): BaseApiController
{

    [HttpGet]
    public async Task<ActionResult<PagedList<IntegrationDto>>> GetAll(PaginationParams paginationParams)
    {
        var clients =
            await unitOfWork.IntegrationRepository.GetAllDtosPaged(paginationParams, HttpContext.RequestAborted);

        return Ok(clients);
    }

    [HttpGet("is-configured")]
    public async Task<ActionResult<bool>> IsConfigured([FromQuery] IntegrationType type)
    {
        var client = await unitOfWork.IntegrationRepository
            .GetIntegrationAsync(type, HttpContext.RequestAborted);

        return Ok(client != null);
    }

    [HttpGet("is-locked")]
    public async Task<ActionResult<bool>> IsLocked([FromQuery] IntegrationType type)
    {
        var client = await unitOfWork.IntegrationRepository
            .GetIntegrationAsync(type, HttpContext.RequestAborted);

        return Ok(client is { IsFailed: true });
    }

    [HttpGet("available-types")]
    public async Task<ActionResult<List<IntegrationType>>> GetFreeTypes()
    {
        var inUse = (await unitOfWork.IntegrationRepository
            .GetInUseTypesAsync(HttpContext.RequestAborted))
            .ToHashSet();

        var free = Enum.GetValues<IntegrationType>()
            .Where(t => !inUse.Contains(t))
            .ToList();

        return Ok(free);
    }

    [HttpDelete("{id:guid}/failed-lock")]
    public async Task<IActionResult> ReleaseFailedLock(Guid id)
    {
        await integrationService.ReleaseFailedLock(id, HttpContext.RequestAborted);

        return Ok();
    }

    [HttpPost]
    public async Task<IActionResult> UpdateOrCreate(IntegrationDto integrationDto)
    {
        await integrationService.UpdateIntegrationAsync(integrationDto, HttpContext.RequestAborted);

        return Ok();
    }

    [HttpGet("form")]
    public async Task<ActionResult<FormDefinition>> GetForm([FromQuery] IntegrationType type)
    {
        var form = await integrationService.GetFormDefinitionForType(type, HttpContext.RequestAborted);

        return Ok(form);
    }

    [HttpPost("validate")]
    public async Task<ActionResult<ConfigurationValidationResponseDto>> ValidateIntegrationMetadata(
        [FromQuery] IntegrationType integrationType,
        MetadataBag metadata)
    {
        using var scope = scopeFactory.CreateScope();

        var configurationProvider = scope.ServiceProvider.GetKeyedService<IConfigurationProvider>(integrationType);
        if (configurationProvider is null)
        {
            return NotFound();
        }

        var dto = await configurationProvider.ValidateConfiguration(metadata, HttpContext.RequestAborted);
        return Ok(dto);
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> DeleteIntegration(Guid id)
    {
        await unitOfWork.IntegrationRepository.DeleteById(id, HttpContext.RequestAborted);

        return Ok();
    }


}
