using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Mnema.API.Settings;
using Mnema.Common;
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

public class KavitaConfigurationProvider: IConfigurationProvider
{
    public static readonly IMetadataKey<List<KavitaPathMapping>> PathMappings = MetadataKeys.JsonArray<KavitaPathMapping>(nameof(PathMappings));
    public static readonly IMetadataKey<string> ApiKey = MetadataKeys.String(nameof(ApiKey));
    public static readonly IMetadataKey<string> UrlKey = MetadataKeys.String(nameof(UrlKey));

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

    public Task ReloadConfiguration(CancellationToken cancellationToken) => Task.CompletedTask;
}
