using System.Text.Json.Serialization;

namespace Mnema.Metadata.Mangabaka;

/// <summary>
/// Lists the database dumps available for download, one per day
/// </summary>
internal sealed record MangabakaDumpManifest
{
    private const string SupportedFormat = "zip";
    private const int SupportedSchemaMajorVersion = 2;

    [JsonPropertyName("days")]
    public List<MangabakaDumpDay> Days { get; init; } = [];

    /// <summary>
    /// The newest dump Mnema can read, null if there is none
    /// </summary>
    public MangabakaDumpFile? FindLatestSupported()
    {
        return Days
            .Where(d => IsSupportedSchema(d.SchemaVersion))
            .OrderByDescending(d => d.Date, StringComparer.Ordinal)
            .SelectMany(d => d.Files)
            .FirstOrDefault(IsSupportedFile);
    }

    private static bool IsSupportedSchema(string schemaVersion)
    {
        return int.TryParse(schemaVersion.Split('.')[0], out var major) && major == SupportedSchemaMajorVersion;
    }

    private static bool IsSupportedFile(MangabakaDumpFile file)
    {
        return string.Equals(file.Format, SupportedFormat, StringComparison.OrdinalIgnoreCase)
               && file.Size > 0
               && !string.IsNullOrWhiteSpace(file.Sha256)
               // Becomes part of the url, never accept anything path-like
               && !string.IsNullOrWhiteSpace(file.File)
               && file.File.IndexOfAny(['/', '\\']) < 0
               && !file.File.Contains("..");
    }
}

internal sealed record MangabakaDumpDay
{
    [JsonPropertyName("date")]
    public string Date { get; init; } = string.Empty;

    [JsonPropertyName("schema_version")]
    public string SchemaVersion { get; init; } = string.Empty;

    [JsonPropertyName("files")]
    public List<MangabakaDumpFile> Files { get; init; } = [];
}

internal sealed record MangabakaDumpFile
{
    [JsonPropertyName("format")]
    public string Format { get; init; } = string.Empty;

    [JsonPropertyName("file")]
    public string File { get; init; } = string.Empty;

    [JsonPropertyName("size")]
    public long Size { get; init; }

    [JsonPropertyName("sha256")]
    public string Sha256 { get; init; } = string.Empty;
}
