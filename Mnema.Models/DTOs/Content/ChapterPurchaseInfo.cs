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
    /// <summary>
    /// Has to be reachable from outside of Mnema
    /// </summary>
    public string? CoverUrl { get; init; }
    /// <summary>
    /// Only set if there is a single chapter
    /// </summary>
    public string? ChapterCoverUrl { get; init; }
    public required IReadOnlyList<ChapterPurchase> Chapters { get; init; }

    public int TotalPrice => Chapters.Sum(c => c.Price ?? 0);

    /// <summary>
    /// The chapters, grouped by why they weren't bought
    /// </summary>
    /// <param name="maxChapters"></param>
    /// <param name="pointsFormat">Has to be localized when shown to a user</param>
    /// <param name="moreFormat">Has to be localized when shown to a user</param>
    public string ToMessage(int maxChapters = int.MaxValue, string pointsFormat = "{0} points", string moreFormat = "…and {0} more")
    {
        var groups = Chapters
            .Take(maxChapters)
            .GroupBy(c => c.FailureReason)
            .Select(g =>
            {
                var chapters = string.Join("\n", g.Select(c => ToMessage(c, pointsFormat)));
                return g.Key == null ? chapters : $"{g.Key}\n{chapters}";
            });

        var message = string.Join("\n\n", groups);

        return Chapters.Count > maxChapters ? $"{message}\n{string.Format(moreFormat, Chapters.Count - maxChapters)}" : message;
    }

    private static string ToMessage(ChapterPurchase purchase, string pointsFormat)
    {
        return purchase.Price == null ? $"• {purchase.Title}" : $"• {purchase.Title} ({string.Format(pointsFormat, purchase.Price)})";
    }
}
