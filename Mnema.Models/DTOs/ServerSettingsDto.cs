using System;
using System.Collections.Generic;

namespace Mnema.Models.DTOs;

public sealed record AutoSearchPreset(string Name, List<string> Titles);

public class ServerSettingsDto
{
    public string Host { get; set; }
    public string DownloadDir { get; set; }
    public int MaxConcurrentImages { get; set; }
    public string InstalledVersion { get; set; }
    public string FirstInstalledVersion { get; set; }
    public DateTime InstallDate { get; set; }
    public DateTime LastUpdateDate { get; set; }
    public int AutoDisableProviderAfter { get; set; }
    public bool ImageConversionLossless { get; set; }
    public int ImageConversionQuality { get; set; }
    public List<AutoSearchPreset> SearchPresets { get; set; } = [];
}

public class UpdateServerSettingsDto
{
    public string Host { get; set; }
    public string DownloadDir { get; set; }
    public int MaxConcurrentImages { get; set; }
    public int AutoDisableProviderAfter { get; set; }
    public bool ImageConversionLossless { get; set; }
    public int ImageConversionQuality { get; set; }
    public List<AutoSearchPreset> SearchPresets { get; set; } = [];
}
