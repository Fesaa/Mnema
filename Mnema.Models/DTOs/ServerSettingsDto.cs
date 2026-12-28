using System;
using System.Collections.Generic;
using Mnema.Models.GenericForms;

namespace Mnema.Models.DTOs;

public sealed record AutoSearchPreset(
    [property: FormField, FormRequired] string Name,
    [property: FormField, FormNotEmpty] List<string> Titles);

public class ServerSettingsDto
{
    public string Host { get; set; }
    public string DownloadDir { get; set; }
    public string Language { get; set; }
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

[Form("settings.server")]
public class UpdateServerSettingsDto
{
    [FormField(Group = "general")]
    public string Host { get; set; }
    [FormField(Group = "general")]
    public string DownloadDir { get; set; }
    [FormRequired]
    [SelectField(Group = "general", DefaultValue = "en")]
    public string Language { get; set; } = "en";
    [FormField(Group = "general")]
    [FormRequired, FormMin(1), FormMax(5)]
    public int MaxConcurrentImages { get; set; }
    [FormRequired, FormMin(0)]
    [FormField(Group = "general")]
    public int AutoDisableProviderAfter { get; set; }
    [FormRequired]
    [FormField(Group = "general")]
    public bool ImageConversionLossless { get; set; }
    [FormField(Group = "general")]
    [FormRequired, FormMin(0), FormMax(100)]
    public int ImageConversionQuality { get; set; }
    [ArrayField(Group = "search", Inline = true)]
    public List<AutoSearchPreset> SearchPresets { get; set; } = [];
}
