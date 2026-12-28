using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using Mnema.Common;
using Mnema.Models.Enums;
using Mnema.Models.GenericForms;

namespace Mnema.Models.DTOs.Content;

[Form("downloads.download-modal")]
public sealed record DownloadRequestDto: IValidatableObject
{
    public required Provider Provider { get; set; }
    public required string Id { get; set; }
    /// <summary>
    /// I.e. Torrent magnet url
    /// </summary>
    public string? DownloadUrl { get; set; }

    [DirectoryField(Key = "dir"), FormRequired]
    public required string BaseDir { get; set; }

    [JsonPropertyName("title")]
    public required string TempTitle { get; set; }

    [Required]
    [FormField(Key = "start-immediately", DefaultValue = true)]
    public bool StartImmediately { get; set; }

    public required MetadataBag Metadata { get; set; }

    /// <summary>
    /// The acquired release this download was started for. One is created when the download starts if null
    /// </summary>
    public Guid? AcquiredReleaseId { get; set; }

    /// <summary>
    /// Name of the release on the provider, if it differs from <see cref="TempTitle"/>
    /// </summary>
    public string? ReleaseName { get; set; }

    /// <summary>
    /// The only files in the torrent to download. Everything that is missing if null
    /// </summary>
    public List<string>? SourcePaths { get; set; }

    /// <summary>
    /// The files in <see cref="SourcePaths"/> that replace a file in the library
    /// </summary>
    public List<string> UpgradePaths { get; set; } = [];

    public T GetKey<T>(IMetadataKey<T> key)
    {
        return Metadata.GetKey(key);
    }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (GetKey(RequestConstants.IsGroupedDownload))
        {
            var hasMangabaka = Metadata.HasKey(RequestConstants.MangaBakaKey);
            var hasHardcover = Metadata.HasKey(RequestConstants.HardcoverSeriesIdKey);

            if (!hasMangabaka && !hasHardcover)
            {
                yield return new ValidationResult(
                    $"Grouped downloads must be linked to external metadata",
                    [RequestConstants.MangaBakaKey.Key, RequestConstants.HardcoverSeriesIdKey.Key]
                );
            }
        }
    }
}
