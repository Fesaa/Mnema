using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Hangfire;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Mnema.API.Connections;
using Mnema.API.Data;
using Mnema.API.Settings;
using Mnema.Common;
using Mnema.Common.Exceptions;
using Mnema.Models.DTOs.Content;
using Mnema.Models.DTOs.UI;
using Mnema.Models.Entities.Content;

namespace Mnema.Services;

public class IntegrationService(ILogger<IntegrationService> logger, IUnitOfWork unitOfWork,
    IServiceProvider serviceProvider, IConnectionService connectionService): IIntegrationService
{
    public async Task MarkAsFailed(Guid id, CancellationToken cancellationToken)
    {
        var client = await unitOfWork.IntegrationRepository.GetById(id, cancellationToken);
        if (client == null) return;

        client.IsFailed = true;
        client.FailedAt = DateTime.UtcNow;

        unitOfWork.IntegrationRepository.Update(client);
        await unitOfWork.CommitAsync(cancellationToken);

        BackgroundJob.Schedule(
            ()  => ReleaseFailedLock(id, CancellationToken.None),
            TimeSpan.FromHours(1));

        connectionService.CommunicateIntegrationEvent(client);
    }

    public async Task ReleaseFailedLock(Guid id, CancellationToken cancellationToken)
    {
        var client = await unitOfWork.IntegrationRepository.GetById(id, cancellationToken);
        if (client is not { IsFailed: true }) return;

        logger.LogInformation("Releasing failed lock on Integration {Id} of type {Type}", client.Id, client.Type);

        client.IsFailed = false;
        client.FailedAt = null;

        unitOfWork.IntegrationRepository.Update(client);
        await unitOfWork.CommitAsync(cancellationToken);

        connectionService.CommunicateIntegrationEvent(client);
    }

    public async Task UpdateIntegrationAsync(IntegrationDto dto, CancellationToken cancellationToken)
    {
        var configurationProvider = serviceProvider.GetKeyedService<IConfigurationProvider>(dto.Type);
        if (configurationProvider == null)
            throw new BadRequestException($"Integration with type {dto.Type} cannot be configured");

        var client = await unitOfWork.IntegrationRepository.GetById(dto.Id, cancellationToken);
        if (client == null)
        {
            var allowedTypes = await GetFreeTypesAsync(cancellationToken);
            if (!allowedTypes.Contains(dto.Type))
                throw new BadRequestException($"Integration with type {dto.Type} has already been configured");

            client = new Integration();
        }

        client.Name = dto.Name;
        client.Type = dto.Type;

        client.Metadata = new MetadataBag();
        foreach (var control in await configurationProvider.GetFormControls(cancellationToken))
        {
            if (dto.Metadata.TryGetValue(control.Key, out var value))
                client.Metadata[control.Key] = value;
        }

        if (client.Id.Equals(Guid.Empty))
        {
            unitOfWork.IntegrationRepository.Add(client);
        }
        else
        {
            unitOfWork.IntegrationRepository.Update(client);
        }

        await unitOfWork.CommitAsync(cancellationToken);

        await configurationProvider.ReloadConfiguration(cancellationToken);
    }

    public async Task<List<IntegrationType>> GetFreeTypesAsync(CancellationToken cancellationToken)
    {
        var inUseTypes = (await unitOfWork.IntegrationRepository
            .GetInUseTypesAsync(cancellationToken)).ToHashSet();

        return Enum.GetValues<IntegrationType>()
            .Where(c => !inUseTypes.Contains(c))
            .ToList();
    }

    public async Task<FormDefinition?> GetFormDefinitionForType(IntegrationType type, CancellationToken cancellationToken)
    {
        var configurationProvider = serviceProvider.GetKeyedService<IConfigurationProvider>(type);
        if (configurationProvider == null)
            return null;

        var freeTypes = await GetFreeTypesAsync(cancellationToken);
        if (!freeTypes.Contains(type))
            freeTypes.Add(type);

        return new FormDefinition
        {
            Key = $"settings.integration.{type.ToString()}",
            Controls = [
                new TextFieldDefinition
                {
                    Key = "name",
                    Field = "name",
                    ForceSingle = true,
                    Validators = FormValidatorsBuilder.Required
                },
                FormFieldDefinitions.EnumDropDown("type", "pipes.integration-type-pipe", freeTypes) with
                {
                    Hidden = true,
                },
                ..await configurationProvider.GetFormControls(cancellationToken)
            ],
        };
    }
}
