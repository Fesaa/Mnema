using Mnema.API.Settings;
using Mnema.Common;
using Mnema.Models.DTOs.UI;

namespace Mnema.Metadata.Hardcover;

public class HardcoverMetadataConfiguration: IConfigurationProvider
{
    internal static readonly IMetadataKey<bool> OnlyUseSubtitleAsChapterTitle = MetadataKeys.Bool(nameof(OnlyUseSubtitleAsChapterTitle));
    public static readonly IMetadataKey<IEnumerable<string>> EditionLanguages = MetadataKeys.CleanStrings(nameof(EditionLanguages));

    public Task<List<FormFieldDefinition>> GetFormControls(CancellationToken cancellationToken)
    {
        return Task.FromResult(new List<FormFieldDefinition>()
        {
            new SwitchFieldDefinition()
            {
                Key = OnlyUseSubtitleAsChapterTitle.Key,
            },
            new CommaSeparatedValuesFieldDefinition
            {
                Key = EditionLanguages.Key,
                ForceSingle = true,
            }
        });
    }

    public Task ReloadConfiguration(CancellationToken cancellationToken) => Task.CompletedTask;
}
