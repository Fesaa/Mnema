using System;
using System.Collections.Generic;
using Mnema.API.Localization;
using Mnema.Common;
using Mnema.Models.DTOs;

namespace Mnema.API.Settings;

public static class ServerSettingKeys
{
    public static readonly IMetadataKey<Version?> InstalledVersion =
        MetadataKeys.Version("installedVersion");

    public static readonly IMetadataKey<Version?> FirstInstalledVersion =
        MetadataKeys.Version("firstInstalledVersion");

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

    public static readonly IMetadataKey<string> Language =
        MetadataKeys.String(nameof(Language), ILocalizationService.DefaultLanguage);

    public static readonly IMetadataKey<string> DownloadDir =
        MetadataKeys.String(nameof(DownloadDir));

    public static readonly IMetadataKey<List<AutoSearchPreset>> AutoSearchPresets =
        MetadataKeys.JsonList<AutoSearchPreset>(nameof(AutoSearchPresets));
}
