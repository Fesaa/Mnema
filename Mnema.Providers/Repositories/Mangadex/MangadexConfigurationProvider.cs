using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Mnema.API.Settings;
using Mnema.Common;
using Mnema.Models.DTOs.UI;
using Mnema.Models.GenericForms;

namespace Mnema.Providers.Mangadex;

public class MangadexConfigurationProvider: IConfigurationProvider
{
    [FormField(ForceSingle = true)]
    internal static readonly IMetadataKey<IEnumerable<string>> BlockedGroups = MetadataKeys.Strings("blockedGroups");

    public Task<List<FormFieldDefinition>> GetFormControls(CancellationToken cancellationToken)
    {
        return Task.FromResult(FormGenerator.ForKeys(typeof(MangadexConfigurationProvider)));
    }

    public Task ReloadConfiguration(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }
}
