using Microsoft.EntityFrameworkCore;
using Mnema.Common;
using Mnema.Models.Entities.Attributes;
using Mnema.Models.Enums;
using Mnema.Models.GenericForms;

namespace Mnema.Models.Entities;

[PrimaryKey(nameof(Provider))]
public class ProviderSettings
{
    public Provider Provider { get; set; }

    [JsonColumn]
    [ProtectedColumn]
    public MetadataBag Settings { get; set; } = new();

    public bool IsEnabled => !Settings.GetKey(Disable);

    public T GetKey<T>(IMetadataKey<T> key) => Settings.GetKey(key);

    [FormField]
    public static readonly IMetadataKey<bool> Disable = MetadataKeys.Bool("disabled");
    public static readonly IMetadataKey<int> ConsecutiveFailures = MetadataKeys.Int("consecutive_failures", 0);
    [FormField]
    public static readonly IMetadataKey<bool> BlockAutomaticDownloads = MetadataKeys.Bool("block_automatic_downloads");

}
