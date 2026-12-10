using System;
using System.Collections.Generic;
using System.Globalization;

namespace Mnema.Common.Helpers;

/// <summary>
/// Handles all things parsing of External Ids (weblinks, not set checks, anilist:X)
/// </summary>
/// <remarks>Copied and adjusted from Kavita</remarks>
public static class ExternalIdParser
{
    private const string AniListWeblinkWebsite = "https://anilist.co/manga/";
    private const string MalWeblinkWebsite = "https://myanimelist.net/manga/";
    private const string HardcoverStaffWebsite = "https://hardcover.app/id/authors/";
    private const string HardcoverSeriesWebsite = "https://hardcover.app/id/series/";
    private const string HardcoverBookWebsite = "https://hardcover.app/id/book/";
    private const string MangaBakaWebsite = "https://mangabaka.org/";

    private static readonly Dictionary<string, int> WeblinkExtractionMap = new()
    {
        {AniListWeblinkWebsite, 0},
        {MalWeblinkWebsite, 0},
        {HardcoverSeriesWebsite, 0},
        {HardcoverBookWebsite, 0},
        {HardcoverStaffWebsite, 0},
        {MangaBakaWebsite, 0},
    };

    public static string? GetMalId(string? weblinks)
    {
        return ExtractId<string?>(weblinks, MalWeblinkWebsite);
    }

    public static int? GetAniListId(string? weblinks)
    {
        return ExtractId<int?>(weblinks, AniListWeblinkWebsite);
    }

    public static int GetMangaBakaId(string? weblinks)
    {
        return ExtractId<int?>(weblinks, MangaBakaWebsite) ?? 0;
    }

    public static int GetHardcoverSeriesId(string? weblinks)
    {
        return ExtractId<int?>(weblinks, HardcoverSeriesWebsite) ?? 0;
    }

    /// <summary>
    /// Extract an ID from a given weblink
    /// </summary>
    /// <param name="webLinks"></param>
    /// <param name="website"></param>
    /// <returns></returns>
    private static T? ExtractId<T>(string? webLinks, string website)
    {
        if (string.IsNullOrEmpty(webLinks)) return default;

        var index = WeblinkExtractionMap[website];
        foreach (var webLink in webLinks.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!webLink.StartsWith(website)) continue;

            var tokens = webLink.Split(website)[1].Split('/');
            var value = tokens[index];

            if (typeof(T) == typeof(int?))
            {
                if (int.TryParse(value, CultureInfo.InvariantCulture, out var intValue)) return (T)(object)intValue;
            }
            else if (typeof(T) == typeof(int))
            {
                if (int.TryParse(value, CultureInfo.InvariantCulture, out var intValue)) return (T)(object)intValue;

                return default;
            }
            else if (typeof(T) == typeof(long?))
            {
                if (long.TryParse(value, CultureInfo.InvariantCulture, out var longValue)) return (T)(object)longValue;
            }
            else if (typeof(T) == typeof(string))
            {
                return (T)(object)value;
            }
        }

        return default;
    }
}
