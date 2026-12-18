using System;
using System.Collections.Generic;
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

}
