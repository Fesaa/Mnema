using System;
using Microsoft.EntityFrameworkCore;
using Mnema.Models.Entities.Interfaces;
using Mnema.Models.Enums;

namespace Mnema.Models.Entities.Content;

[Index(nameof(Provider), nameof(State))]
public class ChapterPurchase: IEntityDate, IDatabaseEntity
{
    public Guid Id { get; set; }

    /// <summary>
    /// Null if the series has been deleted
    /// </summary>
    public required Guid? MonitoredSeriesId { get; set; }
    public MonitoredSeries? MonitoredSeries { get; set; }
    /// <summary>
    /// Title at the time of the purchase, so it's still known after the series has been deleted
    /// </summary>
    public required string SeriesTitle { get; set; }

    public required Provider Provider { get; set; }

    public required string ExternalId { get; set; }
    public required string ChapterId { get; set; }

    public required string Title { get; set; }
    public string? CoverUrl { get; set; }
    public required string Language { get; set; }

    public required int Order { get; set; }
    public int? Price { get; set; }

    public required ChapterPurchaseState State { get; set; }
    public string? FailureReason { get; set; }

    public DateTime CreatedUtc { get; set; }
    public DateTime LastModifiedUtc { get; set; }
}

public enum ChapterPurchaseState
{
    /// <summary>
    /// Not a purchase, the latest chapter that was checked. At most one per series, nothing up to and including it is bought
    /// </summary>
    Baseline = 0,
    /// <summary>
    /// Saved before buying. If it stays like this, the outcome is unknown
    /// </summary>
    Pending = 1,
    Bought = 2,
    NotBought = 3,
    AlreadyUnlocked = 4,
}
