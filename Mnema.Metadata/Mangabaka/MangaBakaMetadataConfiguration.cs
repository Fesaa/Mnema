using Mnema.API.Settings;
using Mnema.Common;
using Mnema.Models.DTOs.UI;

namespace Mnema.Metadata.Mangabaka;


internal class MangaBakaMetadataConfiguration: IConfigurationProvider
{
    internal static readonly IMetadataKey<IEnumerable<string>> SeriesNameLanguagePriority = MetadataKeys.Strings(nameof(SeriesNameLanguagePriority));
    internal static readonly IMetadataKey<IEnumerable<string>> LocalizedSeriesNameLanguagePriority = MetadataKeys.Strings(nameof(LocalizedSeriesNameLanguagePriority));
    internal static readonly IMetadataKey<MangabakaTagWeight> MinimumTagWeight = MetadataKeys.Enum<MangabakaTagWeight>(nameof(MinimumTagWeight), MangabakaTagWeight.Recurrent);
    internal static readonly IMetadataKey<MangabakaCollectionMedium> CollectionMedium = MetadataKeys.Enum<MangabakaCollectionMedium>(nameof(CollectionMedium), MangabakaCollectionMedium.PreferPhysical);

    public Task<List<FormFieldDefinition>> GetFormControls(CancellationToken cancellationToken)
    {
        return Task.FromResult(new List<FormFieldDefinition>
        {
            new CommaSeparatedValuesFieldDefinition
            {
                Key = SeriesNameLanguagePriority.Key,
                ForceSingle = true,
                Validators = new FormValidatorsBuilder()
                    .WithServerSideValidation("Settings/validate-language-format")
                    .Build()
            },
            new CommaSeparatedValuesFieldDefinition
            {
                Key = LocalizedSeriesNameLanguagePriority.Key,
                ForceSingle = true,
                Validators = new FormValidatorsBuilder()
                    .WithServerSideValidation("Settings/validate-language-format")
                    .Build()
            },
            FormFieldDefinitions.EnumMetadataDropDown(MinimumTagWeight, "pipes.minimum-tag-weight-pipe") with
            {
                DefaultValue = MangabakaTagWeight.Recurrent
            },
            FormFieldDefinitions.EnumMetadataDropDown(CollectionMedium, "pipes.mangabaka-collection-medium-pipe") with
            {
                DefaultValue = MangabakaCollectionMedium.PreferPhysical
            }
        });
    }

    public Task ReloadConfiguration(CancellationToken cancellationToken) => Task.CompletedTask;
}
