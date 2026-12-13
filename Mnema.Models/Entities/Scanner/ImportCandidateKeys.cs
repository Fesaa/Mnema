using Mnema.Common;
using Mnema.Models.Enums;

namespace Mnema.Models.Entities.Scanner;

/// <summary>
/// Keys in <see cref="ImportCandidate.Metadata"/> every source can provide, to create the monitored series
/// </summary>
public static class ImportCandidateKeys
{
    /// <summary>
    /// What the series is. Manga if not set
    /// </summary>
    public static readonly IMetadataKey<ContentFormat?> ContentFormat = MetadataKeys.OptionalEnum<ContentFormat>(nameof(ContentFormat));

    /// <summary>
    /// What the series' files are. Archive if not set
    /// </summary>
    public static readonly IMetadataKey<Format?> Format = MetadataKeys.OptionalEnum<Format>(nameof(Format));
}
