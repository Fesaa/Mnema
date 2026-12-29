using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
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
using Mnema.Models.GenericForms;

namespace Mnema.Services;

public class IntegrationService(ILogger<IntegrationService> logger, IUnitOfWork unitOfWork,
    IServiceProvider serviceProvider, IConnectionService connectionService): IIntegrationService
{
    private static readonly TimeSpan LockDuration = TimeSpan.FromHours(1);

    public async Task MarkAsFailed(Guid id, string? message, CancellationToken cancellationToken)
    {
        var client = await unitOfWork.IntegrationRepository.GetById(id, cancellationToken);
        if (client == null) return;

        var alreadyLocked = client.IsFailed;

        client.IsFailed = true;
        client.FailedAt = DateTime.UtcNow;
        client.FailedMessage = message;

        unitOfWork.IntegrationRepository.Update(client);
        await unitOfWork.CommitAsync(cancellationToken);

        BackgroundJob.Schedule(
            ()  => ReleaseExpiredLock(id, CancellationToken.None),
            LockDuration);

        if (alreadyLocked) return;

        connectionService.CommunicateIntegrationEvent(client);
    }

    public async Task ReleaseExpiredLock(Guid id, CancellationToken cancellationToken)
    {
        var client = await unitOfWork.IntegrationRepository.GetById(id, cancellationToken);
        if (client?.FailedAt > DateTime.UtcNow - LockDuration) return;

        await ReleaseFailedLock(id, cancellationToken);
    }

    public async Task ReleaseFailedLock(Guid id, CancellationToken cancellationToken)
    {
        var client = await unitOfWork.IntegrationRepository.GetById(id, cancellationToken);
        if (client is not { IsFailed: true }) return;

        logger.LogInformation("Releasing failed lock on Integration {Id} of type {Type}", client.Id, client.Type);

        client.IsFailed = false;
        client.FailedAt = null;
        client.FailedMessage = null;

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

        // The new configuration is saved, an aborted request should not lock the integration or skip the reload
        var validation = await configurationProvider.ValidateConfiguration(client.Metadata, CancellationToken.None);
        if (validation.Success)
        {
            await ReleaseFailedLock(client.Id, CancellationToken.None);
        }
        else
        {
            await MarkAsFailed(client.Id, validation.ErrorMessage, CancellationToken.None);
        }

        await configurationProvider.ReloadConfiguration(CancellationToken.None);
    }

    public async Task<List<IntegrationType>> GetFreeTypesAsync(CancellationToken cancellationToken)
    {
        var inUseTypes = (await unitOfWork.IntegrationRepository
            .GetInUseTypesAsync(cancellationToken)).ToHashSet();

        return Enum.GetValues<IntegrationType>()
            .Where(c => !inUseTypes.Contains(c))
            .Where(c => typeof(IntegrationType).GetField(c.ToString())?.GetCustomAttribute<ObsoleteAttribute>() == null)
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

        return FormGenerator.For<IntegrationDto>($"settings.integration.{type}")
            .Options(i => i.Type, freeTypes)
            .Append(await configurationProvider.GetFormControls(cancellationToken))
            .Build();
    }
}
