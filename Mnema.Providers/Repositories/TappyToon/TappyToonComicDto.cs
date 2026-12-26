using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;
using Mnema.Common.Extensions;
using Mnema.Models.Internal;

namespace Mnema.Providers.Repositories.TappyToon;

public record TappyToonComic
{
    private const string SeriesProxy = "api/proxy/tappytoon/covers/series/";
    private const string ComicsProxy = "api/proxy/tappytoon/covers/comics/";

    public int Id { get; set; }
    public string Slug { get; set; }
    public string Locale { get; set; }
    public string Category { get; set; }

    public string Title { get; set; }

    public string LongDescription { get; set; }
    /// <summary>
    /// Landscape
    /// </summary>
    public string CoverImageUrl { get; set; }
    /// <summary>
    /// Portrait
    /// </summary>
    public string? PosterThumbnailUrl { get; set; }
    public Dictionary<string, TappyToonImage>? Images { get; set; }

    public int TotalChaptersCount { get; set; }
    public int? UnreadChaptersCount { get; set; }
    public bool IsCompleted { get; set; }
    public bool IsSuperHighQualitySupported { get; set; }

    public List<TappyToonAuthor> Authors { get; set; }
    public List<TappyToonGenre> Genres { get; set; }
    /// <summary>
    /// Tags
    /// </summary>
    public List<string> MajorLabels { get; set; }

    public string CoverUrl(bool proxy = true)
    {
        var url = PosterThumbnailUrl.OrNonEmpty(CoverImageUrl);
        return proxy ? Proxied(url) : url;
    }

    /// <summary>
    /// Landscape, without the title on it
    /// </summary>
    public string? BackgroundUrl()
    {
        return Images?.GetValueOrDefault("cover/wide_wo")?.Url is { Length: > 0 } url ? Proxied(url) : null;
    }

    private static string Proxied(string url)
    {
        if (url.StartsWith(SharedConstants.TappyToonSeriesImageBase, StringComparison.Ordinal))
            return $"proxy/tappytoon/covers/series/{url.RemovePrefix(SharedConstants.TappyToonSeriesImageBase)}";

        if (url.StartsWith(SharedConstants.TappyToonComicsImageBase, StringComparison.Ordinal))
            return $"proxy/tappytoon/covers/comics/{url.RemovePrefix(SharedConstants.TappyToonComicsImageBase)}";

        return url;
    }

    /// <summary>
    /// The cover saved on a monitored series is proxied, which can't be loaded from outside of Mnema
    /// </summary>
    public static string? WithoutProxy(string? coverUrl)
    {
        if (string.IsNullOrEmpty(coverUrl)) return null;
        if (coverUrl.StartsWith("http", StringComparison.Ordinal)) return coverUrl;

        if (coverUrl.StartsWith(SeriesProxy, StringComparison.Ordinal))
            return SharedConstants.TappyToonSeriesImageBase + coverUrl.RemovePrefix(SeriesProxy);

        if (coverUrl.StartsWith(ComicsProxy, StringComparison.Ordinal))
            return SharedConstants.TappyToonComicsImageBase + coverUrl.RemovePrefix(ComicsProxy);

        return null;
    }
}

public record TappyToonChapter
{
    public int Id { get; set; }
    public int ComicId { get; set; }
    public int Order { get; set; }
    public string Title { get; set; }
    public bool IsUserUnlocked { get; set; }
    public bool IsFree { get; set; }
    public bool IsAccessible { get; set; }
    public string? ThumbnailUrl { get; set; }
    public List<TappyToonPrice>? Prices { get; set; }

    [JsonIgnore]
    public bool IsLocked => !IsUserUnlocked && !IsFree;
    [JsonIgnore]
    public int? PointPrice => Prices?.FirstOrDefault(p => p.Currency == TappyToonPrice.Point)?.Amount;

    public string? ProxiedThumbnailUrl()
    {
        return ThumbnailUrl?.StartsWith(SharedConstants.TappyToonEpisodeImageBase, StringComparison.Ordinal) == true
            ? $"proxy/tappytoon/covers/episode/{ThumbnailUrl.RemovePrefix(SharedConstants.TappyToonEpisodeImageBase)}"
            : ThumbnailUrl;
    }
}

public record TappyToonImage
{
    public string Url { get; set; }
}

public record TappyToonPrice
{
    public const string Point = "point";

    public string Currency { get; set; }
    public int Amount { get; set; }
}

public record TappyToonUnlockRequest
{
    public required int ComicId { get; init; }
    public required List<int> ChapterIds { get; init; }
    public required string Currency { get; init; }
    /// <summary>
    /// The price we expect to pay, refused if it's different
    /// </summary>
    public required int Amount { get; init; }
    public int BonusPoint { get; init; }
    public string UnlockerBenefit { get; init; } = "discount";
    public string UnlockOption { get; init; } = "unlock_single";
    public bool SkipAgeRatingRestriction { get; init; } = true;
}

public record TappyToonUnlockResponse
{
    public List<int>? ChapterIds { get; set; }
}

public record TappyToonError
{
    public int? Code { get; set; }
}

public record TappyToonContents
{
    public List<TappyToonMedia> Media { get; set; }
}

public record TappyToonMedia
{
    public int SortKey { get; set; }
    public string Path { get; set; }
}

public record TappyToonGenre
{
    public int Id { get; set; }
    public string Name { get; set; }
}

public record TappyToonAuthor
{
    public int Id { get; set; }
    public string Name { get; set; }
}
