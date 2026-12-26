using System;
using System.Collections.Generic;
using System.Linq;
using Mnema.Models.Entities.Content;
using Mnema.Models.Enums;

namespace Mnema.Models.DTOs.Content;

/// <summary>
/// Chapters of a monitored series that were bought, or that the user has to buy themselves
/// </summary>
public sealed record ChapterPurchaseInfo
{
    public required Guid MonitoredSeriesId { get; init; }
    public required string SeriesTitle { get; init; }
    public required Provider Provider { get; init; }
    public required string Url { get; init; }
    public required IReadOnlyList<ChapterPurchase> Chapters { get; init; }

    public string ToMessage() => string.Join("\n", Chapters.Select(ToMessage));

    private static string ToMessage(ChapterPurchase purchase)
    {
        var message = purchase.Price == null ? purchase.Title : $"{purchase.Title} ({purchase.Price} points)";

        return purchase.FailureReason == null ? message : $"{message}: {purchase.FailureReason}";
    }
}
