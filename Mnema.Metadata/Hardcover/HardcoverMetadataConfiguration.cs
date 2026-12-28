using Mnema.API.Settings;
using Mnema.Common;
using Mnema.Models.DTOs.UI;
using Mnema.Models.GenericForms;

namespace Mnema.Metadata.Hardcover;

public class HardcoverMetadataConfiguration: IConfigurationProvider
{
    [FormField(ForceSingle = true)]
    internal static readonly IMetadataKey<bool> OnlyUseSubtitleAsChapterTitle = MetadataKeys.Bool(nameof(OnlyUseSubtitleAsChapterTitle));
    [FormField(ForceSingle = true)]
    public static readonly IMetadataKey<IEnumerable<string>> EditionLanguages = MetadataKeys.CleanStrings(nameof(EditionLanguages));

    public Task<List<FormFieldDefinition>> GetFormControls(CancellationToken cancellationToken)
    {
        return Task.FromResult(FormGenerator.ForKeys(typeof(HardcoverMetadataConfiguration)));
    }

    public Task ReloadConfiguration(CancellationToken cancellationToken) => Task.CompletedTask;
}
