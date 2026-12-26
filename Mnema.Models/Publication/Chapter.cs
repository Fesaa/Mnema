using System;
using System.Collections.Generic;
using System.Globalization;
using Mnema.Models.Enums;

namespace Mnema.Models.Publication;

public sealed record Chapter: IHasPositionMarkers
{
    public required string Id { get; set; }
    public required string Title { get; set; }
    public string FileName { get; set; } = string.Empty;
    public string Summary { get; set; } = string.Empty;

    public required string VolumeMarker { get; set; }
    public required string ChapterMarker { get; set; }
    public float? SortOrder { get; set; }

    public string? CoverUrl { get; set; }
    public string? ThumbnailUrl { get; set; }
    public string? CoverFileFormat { get; set; }
    public string? RefUrl { get; set; }
    public string? Isbn { get; set; }

    public DateTime? ReleaseDate { get; set; }
    public bool IsLocked { get; set; }
    public int? Price { get; set; }
    public IList<Tag> Tags { get; set; } = [];
    public IList<Person> People { get; set; } = [];

    public IList<string> TranslationGroups { get; set; } = [];

    public MetadataProvider? MetadataProvider { get; set; }

    public bool IsOneShot => string.IsNullOrEmpty(ChapterMarker) && string.IsNullOrEmpty(VolumeMarker);

    public override string ToString()
    {
        return $"Chapter(Volume={VolumeMarker},Chapter={ChapterMarker},Id={Id})";
    }

    private const NumberStyles NumberStyle = NumberStyles.AllowDecimalPoint
                                             | NumberStyles.AllowLeadingSign
                                             | NumberStyles.Float;

    public float? VolumeNumber()
    {
        if (string.IsNullOrEmpty(VolumeMarker)) return null;

        if (float.TryParse(VolumeMarker, NumberStyle, CultureInfo.InvariantCulture, out var volume)) return volume;

        if (float.TryParse(VolumeMarker, NumberStyle, CultureInfo.CurrentCulture, out var volume2)) return volume2;

        return null;
    }

    public float? ChapterNumber()
    {
        if (string.IsNullOrEmpty(ChapterMarker)) return null;

        if (float.TryParse(ChapterMarker, NumberStyle, CultureInfo.InvariantCulture, out var chapter)) return chapter;

        if (float.TryParse(ChapterMarker, NumberStyle, CultureInfo.CurrentCulture, out var chapter2)) return chapter2;

        return null;
    }
}
