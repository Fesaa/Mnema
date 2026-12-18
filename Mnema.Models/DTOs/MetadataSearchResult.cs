using System;
using System.Collections.Generic;
using Mnema.Models.Enums;
using Mnema.Models.Publication;

namespace Mnema.Models.DTOs;

public sealed record MetadataSearchResult: Series
{

    /// <summary>
    /// Present if the matched series is already monitored
    /// </summary>
    public List<Guid> MonitoredSeriesId { get; set; } = [];

    /// <summary>
    /// Amount of volumes/books the provider knows about. Not necessarily final, null if unknown
    /// </summary>
    public float? KnownVolumes { get; set; }

    /// <summary>
    /// Amount of chapters the provider knows about. Not necessarily final, null if unknown
    /// </summary>
    public float? KnownChapters { get; set; }

    /// <summary>
    /// Whether this is a series or a standalone book (a series holding just that book)
    /// </summary>
    public MetadataKind Kind { get; set; } = MetadataKind.Series;

    /// <summary>
    /// For a <see cref="MetadataKind.Book"/>, the series it belongs to if any
    /// </summary>
    public SeriesReference? PartOfSeries { get; set; }

}

/// <param name="Id">External id of the series</param>
/// <param name="Position">Position of the book within the series, if known</param>
public sealed record SeriesReference(string Id, string Title, float? Position);
