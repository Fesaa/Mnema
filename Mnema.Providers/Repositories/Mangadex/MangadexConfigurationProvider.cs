using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Mnema.API.Settings;
using Mnema.Common;
using Mnema.Models.DTOs.UI;

namespace Mnema.Providers.Mangadex;

public class MangadexConfigurationProvider: IConfigurationProvider
{
    internal static readonly IMetadataKey<IEnumerable<string>> BlockedGroups = MetadataKeys.Strings("blockedGroups");

    public Task<List<FormFieldDefinition>> GetFormControls(CancellationToken cancellationToken)
    {
        return Task.FromResult(new List<FormFieldDefinition>
        {
            new CommaSeparatedValuesFieldDefinition
            {
                Key = BlockedGroups.Key,
                ForceSingle = true,
            }
        });
    }

    public Task ReloadConfiguration(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }
}
