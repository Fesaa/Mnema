using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Mnema.API.Data;
using Mnema.API.Settings;
using Mnema.Common;
using Mnema.Models.DTOs.UI;
using Mnema.Models.Entities;
using Mnema.Models.Enums;

namespace Mnema.Services;

public class ProviderSettingsService(ILogger<ProviderSettingsService> logger, IServiceProvider serviceProvider, IUnitOfWork unitOfWork): IProviderSettingsService
{
    private const string FormKey = "settings.provider-settings-form";

    public async Task UpdateSettings(Provider provider, MetadataBag settings, CancellationToken ct)
    {
        var providerSettings = await unitOfWork.ProviderSettingsRepository.GetSettingsForProvider(provider, ct);
        var formDefinition = await GetSettingsForm(provider, ct);

        foreach (var key in formDefinition.Controls.Select(c => c.Key))
        {
            if (settings.TryGetValue(key, out var value))
            {
                providerSettings.Settings[key] = value;
            }
        }

        unitOfWork.ProviderSettingsRepository.Update(providerSettings);
        await unitOfWork.CommitAsync(ct);

        var configurationProvider = serviceProvider.GetKeyedService<IConfigurationProvider>(provider);
        // Reloading may need a working login, which a disabled provider doesn't have to have
        if (configurationProvider is not null && providerSettings.IsEnabled)
        {
            await configurationProvider.ReloadConfiguration(ct);
        }
    }

    public async Task<bool> IsConfigured(Provider provider, CancellationToken ct)
    {
        var form = await GetSettingsForm(provider, ct);
        var providerSettings = await unitOfWork.ProviderSettingsRepository.GetSettingsForProvider(provider, ct);

        return form.Controls
            .Where(c => c.Validators.ContainsKey("required"))
            .All(c => providerSettings.Settings.GetStrings(c.Key).Any(v => !string.IsNullOrWhiteSpace(v)));
    }

    public async Task<FormDefinition> GetSettingsForm(Provider provider, CancellationToken ct)
    {
        var configurationProvider = serviceProvider.GetKeyedService<IConfigurationProvider>(provider);
        var extraFormControls = await (configurationProvider?.GetFormControls(ct) ?? Task.FromResult(new List<FormFieldDefinition>()));

        return new FormDefinition
        {
            Key = FormKey,
            Controls = [
                new SwitchFieldDefinition
                {
                    Key = ProviderSettings.Disable.Key,
                },
                new SwitchFieldDefinition
                {
                    Key = ProviderSettings.BlockAutomaticDownloads.Key,
                },
                ..extraFormControls.Select(c => c with { TranslationPrefix = c.TranslationPrefix ?? $"{FormKey}.{provider}" })
            ]
        };
    }
}
