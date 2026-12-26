using System;
using Mnema.Common;

namespace Mnema.API.Settings;

public static class ServerSettingKeys
{
    public static readonly IMetadataKey<string> InstalledVersion =
        MetadataKeys.String("installedVersion");

    public static readonly IMetadataKey<string> FirstInstalledVersion =
        MetadataKeys.String("firstInstalledVersion");

    public static readonly IMetadataKey<DateTime> InstallDate =
        MetadataKeys.DateTime("installDate", DateTime.MinValue);

    public static readonly IMetadataKey<DateTime> LastUpdateDate =
        MetadataKeys.DateTime("lastUpdateDate", DateTime.MinValue);

    public static readonly IMetadataKey<int> MaxConcurrentImages =
        MetadataKeys.Int("maxConcurrentImages", 5);

    public static readonly IMetadataKey<int> AutoDisableProviderAfter =
        MetadataKeys.Int("autoDisableProviderAfter", 5);

    public static readonly IMetadataKey<bool> ImageConversionLossless =
        MetadataKeys.Bool("imageConversionLossless");

    public static readonly IMetadataKey<int> ImageConversionQuality =
        MetadataKeys.Int("imageConversionQuality", 80);

    public static readonly IMetadataKey<int> LuceneVersion =
        MetadataKeys.Int(nameof(LuceneVersion));

    public static readonly IMetadataKey<string> Password =
        MetadataKeys.String("password");

    public static readonly IMetadataKey<string> Host =
        MetadataKeys.String(nameof(Host));

    public static readonly IMetadataKey<string> DownloadDir =
        MetadataKeys.String(nameof(DownloadDir));

    /// <summary>
    /// JSON, as only one value is stored per setting. Use <see cref="ISettingsService.GetSettingsAsync"/> to read them
    /// </summary>
    public static readonly IMetadataKey<string> AutoSearchPresets =
        MetadataKeys.String(nameof(AutoSearchPresets), "[]");
}
