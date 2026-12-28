using Mnema.API.Settings;
using Mnema.Common;
using Mnema.Models.DTOs.UI;
using Mnema.Models.GenericForms;

namespace Mnema.Metadata.Mangabaka;


internal class MangaBakaMetadataConfiguration: IConfigurationProvider
{
    [FormField(ForceSingle = true), FormServerValidation("Settings/validate-language-format")]
    internal static readonly IMetadataKey<IEnumerable<string>> SeriesNameLanguagePriority = MetadataKeys.Strings(nameof(SeriesNameLanguagePriority));
    [FormField(ForceSingle = true), FormServerValidation("Settings/validate-language-format")]
    internal static readonly IMetadataKey<IEnumerable<string>> LocalizedSeriesNameLanguagePriority = MetadataKeys.Strings(nameof(LocalizedSeriesNameLanguagePriority));
    [SelectField("pipes.minimum-tag-weight-pipe")]
    internal static readonly IMetadataKey<MangabakaTagWeight> MinimumTagWeight = MetadataKeys.Enum<MangabakaTagWeight>(nameof(MinimumTagWeight), MangabakaTagWeight.Recurrent);
    [SelectField("pipes.mangabaka-collection-medium-pipe")]
    internal static readonly IMetadataKey<MangabakaCollectionMedium> CollectionMedium = MetadataKeys.Enum<MangabakaCollectionMedium>(nameof(CollectionMedium), MangabakaCollectionMedium.PreferPhysical);

    public Task<List<FormFieldDefinition>> GetFormControls(CancellationToken cancellationToken)
    {
        return Task.FromResult(FormGenerator.ForKeys(typeof(MangaBakaMetadataConfiguration)));
    }

    public Task ReloadConfiguration(CancellationToken cancellationToken) => Task.CompletedTask;
}
