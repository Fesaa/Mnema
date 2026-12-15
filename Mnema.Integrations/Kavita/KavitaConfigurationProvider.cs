using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Mnema.API.Settings;
using Mnema.Common;
using Mnema.Models.DTOs;
using Mnema.Models.DTOs.UI;

namespace Mnema.Integrations.Kavita;

/// <summary>
/// Where Kavita sees a directory, and where Mnema does. Needed when both mount the same files differently
/// </summary>
public sealed record KavitaPathMapping
{
    /// <summary>
    /// Path in Kavita
    /// </summary>
    public required string Kavita { get; init; }

    /// <summary>
    /// Matching path in Mnema, relative to the base directory
    /// </summary>
    public required string Mnema { get; init; }
}

public class KavitaConfigurationProvider(ILogger<KavitaConfigurationProvider> logger, IKavitaApiClientFactory kavitaApiClientFactory): IConfigurationProvider
{
    public static readonly IMetadataKey<List<KavitaPathMapping>> PathMappings = MetadataKeys.JsonArray<KavitaPathMapping>(nameof(PathMappings));
    public static readonly IMetadataKey<string> ApiKey = MetadataKeys.String(nameof(ApiKey));
    public static readonly IMetadataKey<string> UrlKey = MetadataKeys.String(nameof(UrlKey));
    public static readonly IMetadataKey<bool> ScanAfterRename = MetadataKeys.Bool(nameof(ScanAfterRename), true);

    public Task<List<FormFieldDefinition>> GetFormControls(CancellationToken cancellationToken)
    {
        return Task.FromResult(new List<FormFieldDefinition>()
        {
            new TextFieldDefinition
            {
                Key = ApiKey.Key,
                Validators = new FormValidatorsBuilder()
                    .WithRequired()
                    .WithMinLength(8)
                    .WithMaxLength(32)
                    .Build()
            },
            new TextFieldDefinition
            {
                Key = UrlKey.Key,
                Validators = new FormValidatorsBuilder()
                    .WithIsUrl()
                    .Build()
            },
            new SwitchFieldDefinition
            {
                Key = ScanAfterRename.Key,
                DefaultValue = true
            },
            new ArrayFieldDefinition
            {
                Key = PathMappings.Key,
                Controls =
                [
                    new TextFieldDefinition
                    {
                        Key = nameof(KavitaPathMapping.Kavita),
                        Field = nameof(KavitaPathMapping.Kavita),
                        Validators = FormValidatorsBuilder.Required
                    },
                    new TextFieldDefinition
                    {
                        Key = nameof(KavitaPathMapping.Mnema),
                        Field = nameof(KavitaPathMapping.Mnema),
                        Validators = FormValidatorsBuilder.Required
                    }
                ]
            },
        });
    }

    public async Task<ConfigurationValidationResponseDto> ValidateConfiguration(MetadataBag metadata, CancellationToken cancellationToken)
    {
        var apiClient = kavitaApiClientFactory.Create(metadata);
        if (apiClient is null) return new ConfigurationValidationResponseDto(false, "Missing metadata");

        try
        {
            var serverInfo = await apiClient.TestConnectionAsync(cancellationToken);
            if (string.IsNullOrEmpty(serverInfo.KavitaVersion))
            {
                return new ConfigurationValidationResponseDto(false, "Missing Kavita version");
            }

            return new ConfigurationValidationResponseDto(true);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to validate Kavita configuration");
            return new ConfigurationValidationResponseDto(false, ex.Message);
        }
    }

    public Task ReloadConfiguration(CancellationToken cancellationToken) => Task.CompletedTask;
}
