using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Kavita.Models.Entities.Enums;
using Microsoft.Extensions.Caching.Memory;
using Mnema.API.Content.Parsing;
using Mnema.Models.Entities.Content;
using Mnema.Models.Enums;
using Mnema.Models.Publication;
using KavitaParser = Kavita.Services.Scanner.Parser;

namespace Mnema.Services;

/// <summary>
/// Filename parsing is done by Kavita's parser, vendored as-is in <c>Parsing/Kavita/Parser.cs</c> (see the README
/// there to update it). This class maps Mnema's types onto it and holds everything Mnema adds on top: its own
/// patterns (tried before Kavita's), series fallback, matching and sorting.
/// </summary>
///
/// Parts of this file were copied and modified from Kavita (https://github.com/Kareadita/Kavita).
/// Original Copyright (c) [2020] majora2007
/// Modifications Copyright (c) 2026 Amelia / Mnema
///
/// This program is free software: you can redistribute it and/or modify
/// it under the terms of the GNU General Public License as published by
/// the Free Software Foundation, either version 3 of the License, or
/// (at your option) any later version.
///
/// This program is distributed in the hope that it will be useful,
/// but WITHOUT ANY WARRANTY; without even the implied warranty of
/// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
/// GNU General Public License for more details.
///
/// You should have received a copy of the GNU General Public License
/// along with this program.  If not, see <https://www.gnu.org/licenses/>.
public partial class ParserService: IParserService
{
    /// <summary>
    /// The Volume Number of Specials to reside in
    /// </summary>
    public const int SpecialVolumeNumber = KavitaParser.SpecialVolumeNumber;

    private const RegexOptions MatchOptions =
        RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant;
    private static readonly TimeSpan RegexTimeout = TimeSpan.FromMilliseconds(2000);

    /// <summary>Mnema only handles archives and epubs, unlike Kavita (pdf, images)</summary>
    private const string SupportedExtensions =
        KavitaParser.ArchiveFileExtensions + "|" + KavitaParser.ImageFileExtensions + "|" + KavitaParser.EpubFileExtension;

    private static readonly Regex ArchiveFileRegex = new(KavitaParser.ArchiveFileExtensions, MatchOptions, RegexTimeout);
    private static readonly Regex EpubFileRegex = new(KavitaParser.EpubFileExtension, MatchOptions, RegexTimeout);
    private static readonly Regex FileExtensionSuffixRegex = new($@"(?:{SupportedExtensions})$", MatchOptions, RegexTimeout);

    private static readonly char[] SeriesSplitCharacters = ['|', '/'];

    // Libgen: [Series N - Series N] Title{Author}(Year, Publisher){Id}, second half of the brackets is often mangled
    private static readonly Regex LibgenRegex = new(
        @"^\[\s*(?:(?<Series>[^\]]*?)\s+)?_?(?<Volume>\d+(?:\.\d+)?)\s+-\s+[^\]]*\]\s*[^{\]]*?\s*\{",
        MatchOptions, RegexTimeout);

    /// <summary>
    /// Tried before Kavita's manga series patterns
    /// </summary>
    private static readonly Regex[] MangaSeriesRegex =
    [
        LibgenRegex,
        // Series 001-005 as v01
        new(@"^(?<Series>.+?)\s+\d+(?:-\d+)?\s+as\s+v(?<Volume>\d+(?:-\d+)?)", MatchOptions, RegexTimeout),
    ];

    /// <summary>
    /// Tried before Kavita's manga volume patterns
    /// </summary>
    private static readonly Regex[] MangaVolumeRegex =
    [
        LibgenRegex,
        // Series 001-005 as v01
        new(@"\bas\s+v(?<Volume>\d+(?:-\d+)?)", MatchOptions, RegexTimeout),
    ];

    private static LibraryType ToLibraryType(ContentFormat type) => type switch
    {
        ContentFormat.Manga => LibraryType.Manga,
        ContentFormat.Comic => LibraryType.Comic,
        ContentFormat.Book => LibraryType.Book,
        ContentFormat.LightNovel => LibraryType.LightNovel,
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, null),
    };

    private static bool UsesMangaPatterns(ContentFormat type) => type is ContentFormat.Manga or ContentFormat.Book or ContentFormat.LightNovel;

    public Format ParseFormat(string filePath)
    {
        return KavitaParser.ParseFormat(filePath) switch
        {
            MangaFormat.Archive => Format.Archive,
            MangaFormat.Epub => Format.Epub,
            _ => Format.Unsupported,
        };
    }

    public Regex FileExtensionsForFormat(Format format)
    {
        return format switch
        {
            Format.Archive => ArchiveFileRegex,
            Format.Epub => EpubFileRegex,
            _ => throw new ArgumentOutOfRangeException(nameof(format), format, null)
        };
    }

    public string ParseSeries(string filename, ContentFormat type)
    {
        var series = UsesMangaPatterns(type) ? MatchSeries(filename) : string.Empty;
        if (string.IsNullOrEmpty(series))
            series = KavitaParser.ParseSeries(filename, ToLibraryType(type));

        if (!string.IsNullOrEmpty(series)) return series;

        return KavitaParser.CleanTitle(FileExtensionSuffixRegex.Replace(filename, string.Empty));
    }

    public List<string> ParseSeriesCollection(string series)
    {
        const StringSplitOptions splitOptions = StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries;
        var matchedSeries = new List<string>();

        foreach (var splitCharacter in SeriesSplitCharacters)
        {
            if (!series.Contains(splitCharacter)) continue;

            matchedSeries.AddRange(series.Split(splitCharacter, splitOptions));
        }

        return matchedSeries
            .Append(series)
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Distinct()
            .ToList();
    }

    public string ParseVolume(string filename, ContentFormat type)
    {
        var volume = UsesMangaPatterns(type) ? MatchVolume(filename) : string.Empty;
        return string.IsNullOrEmpty(volume) ? KavitaParser.ParseVolume(filename, ToLibraryType(type)) : volume;
    }

    public string ParseChapter(string filename, ContentFormat type)
    {
        return KavitaParser.ParseChapter(filename, ToLibraryType(type));
    }

    private static string MatchSeries(string filename)
    {
        foreach (var regex in MangaSeriesRegex)
        {
            var group = regex.Match(filename).Groups["Series"];
            if (group.Success && !string.IsNullOrWhiteSpace(group.Value))
                return KavitaParser.CleanTitle(group.Value);
        }

        return string.Empty;
    }

    private static string MatchVolume(string filename)
    {
        foreach (var regex in MangaVolumeRegex)
        {
            var group = regex.Match(filename).Groups["Volume"];
            if (group.Success && !string.IsNullOrEmpty(group.Value))
                return KavitaParser.RemoveLeadingZeroes(group.Value);
        }

        return string.Empty;
    }

    public bool IsImage(string filePath) => KavitaParser.IsImage(filePath);

    public bool IsSupportedFile(string filePath) => SupportedExtensionsRegex().IsMatch(filePath);

    public float MinNumberFromRange(string range) => KavitaParser.MinNumberFromRange(range);

    public float MaxNumberFromRange(string range) => KavitaParser.MaxNumberFromRange(range);

    public bool IsCoverImage(string filename) => KavitaParser.IsCoverImage(filename);

    public bool HasBlacklistedFolderInPath(string path) => KavitaParser.HasBlacklistedFolderInPath(path);

    public bool IsDefaultChapter(string? chapterNumber) => KavitaParser.IsDefaultChapter(chapterNumber);

    public string EmptyIfDefaultChapter(string? val)
    {
        return string.IsNullOrEmpty(val) || IsDefaultChapter(val) ? string.Empty : val;
    }

    public bool IsLooseLeafVolume(string? volumeNumber) => KavitaParser.IsLooseLeafVolume(volumeNumber);

    public string EmptyIfLooseLeafVolume(string? volumeNumber)
    {
        return string.IsNullOrEmpty(volumeNumber) || IsLooseLeafVolume(volumeNumber) ? string.Empty : volumeNumber;
    }

    // Parsing takes up to a millisecond, and a search goes through the same thousands of files every time
    private static readonly MemoryCache ParseCache = new(new MemoryCacheOptions { SizeLimit = 100_000 });
    private static readonly MemoryCacheEntryOptions ParseCacheOptions = new() { Size = 1, SlidingExpiration = TimeSpan.FromHours(1) };

    public ParseResult FullParse(string input, ContentFormat type)
    {
        if (ParseCache.TryGetValue((input, type), out ParseResult? cached)) return cached!;

        return ParseCache.Set((input, type), ParseUncached(input, type), ParseCacheOptions);
    }

    private ParseResult ParseUncached(string input, ContentFormat type)
    {
        var series = ParseSeriesCollection(ParseSeries(input, type));
        var volume = ParseVolume(input, type);
        var chapter = ParseChapter(input, type);

        return new ParseResult(
            input,
            series,
            new NumberRange(volume, MinNumberFromRange(volume), MaxNumberFromRange(volume)),
            new NumberRange(chapter, MinNumberFromRange(chapter), MaxNumberFromRange(chapter))
            );
    }

    public bool IsChapter(IHasPositionMarkers item)
    {
        if (string.IsNullOrEmpty(EmptyIfDefaultChapter(item.ChapterMarker))) return false;

        // Full volumes can list the chapters they contain, I.e. v11 c090-098
        return string.IsNullOrEmpty(EmptyIfLooseLeafVolume(item.VolumeMarker)) || !IsRangeMarker(item.ChapterMarker);
    }

    public bool Covers(IHasPositionMarkers file, IHasPositionMarkers other)
    {
        var fileVolume = EmptyIfLooseLeafVolume(file.VolumeMarker);
        var fileChapter = EmptyIfDefaultChapter(file.ChapterMarker);
        var volume = EmptyIfLooseLeafVolume(other.VolumeMarker);
        var chapter = EmptyIfDefaultChapter(other.ChapterMarker);

        // A volume has all of its chapters, but a chapter never has a full volume
        if (string.IsNullOrEmpty(fileChapter))
            return fileVolume == volume && (!string.IsNullOrEmpty(volume) || string.IsNullOrEmpty(chapter));
        if (string.IsNullOrEmpty(chapter))
            return false;

        if (!string.IsNullOrEmpty(fileVolume) && !string.IsNullOrEmpty(volume) && fileVolume != volume)
            return false;

        return fileChapter == chapter
            || (IsRangeMarker(fileChapter)
                && MinNumberFromRange(chapter) >= MinNumberFromRange(fileChapter)
                && MaxNumberFromRange(chapter) <= MaxNumberFromRange(fileChapter));
    }

    public bool CoversFileOf<T>(IEnumerable<T> chapters, T chapter, IHasPositionMarkers file) where T : IHasFilePath
    {
        // The new file is named after the chapter, so that has to cover everything as well
        return chapters
            .Where(c => c.FilePath == chapter.FilePath)
            .All(c => Covers(file, c) && Covers(chapter, c));
    }

    public T? FindMatch<T>(IList<T> items, IHasPositionMarkers item, bool allowPartialVolumeMatch = true) where T : IHasPositionMarkers
    {
        // If both markers are missing, no match can be made
        // Without markers only a single one-shot (e.g. a standalone book) can be matched: there is nothing else it can be
        // The only volume is usually numbered 1, but MangaBaka can number it 0
        if (EmptyOrDefault(item.VolumeMarker) && EmptyOrDefault(item.ChapterMarker))
        {
            return items.Count == 1 && EmptyOrDefault(items[0].ChapterMarker)
                && (EmptyOrDefault(items[0].VolumeMarker) || (allowPartialVolumeMatch && items[0].VolumeMarker is "0" or "1"))
                ? items[0]
                : default;
        }

        // Matching Volume-only chapters
        if (EmptyOrDefault(item.ChapterMarker))
        {
            var volumeMatches = items.Where(c => c.VolumeMarker == item.VolumeMarker).ToList();

            if (volumeMatches.Count == 1)
                return volumeMatches[0];

            return volumeMatches.FirstOrDefault(c => EmptyOrDefault(c.ChapterMarker));
        }

        // Matching Chapter-only chapters
        if (EmptyOrDefault(item.VolumeMarker))
        {
            var chapterOnly = items.FirstOrDefault(c => EmptyOrDefault(c.VolumeMarker) && c.ChapterMarker == item.ChapterMarker);
            if (chapterOnly != null)
            {
                return chapterOnly;
            }

            var chapterRangeMatch = FindInRange(items, item);
            if (chapterRangeMatch != null)
            {
                return chapterRangeMatch;
            }

            if (!allowPartialVolumeMatch)
            {
                return default;
            }

            // The other side carries a volume marker the chapter doesn't (volume removed or never set)
            var chapterMatches = items
                .Where(c => !EmptyOrDefault(c.VolumeMarker) && c.ChapterMarker == item.ChapterMarker)
                .ToList();
            return chapterMatches.Count == 1 ? chapterMatches[0] : default;
        }

        // Exact Match (both Volume and Chapter set)
        var exactMatch = items.FirstOrDefault(c => c.ChapterMarker == item.ChapterMarker && c.VolumeMarker == item.VolumeMarker);
        if (exactMatch != null)
            return exactMatch;

        var rangeMatch = FindInRange(items, item);
        if (rangeMatch != null)
        {
            return rangeMatch;
        }

        if (!allowPartialVolumeMatch)
        {
            return default;
        }

        // The chapter has no volume marker while the other side does (volume removed or never set)
        var looseLeafMatches = items
            .Where(c => EmptyOrDefault(c.VolumeMarker) && c.ChapterMarker == item.ChapterMarker)
            .ToList();
        if (looseLeafMatches.Count == 1)
        {
            return looseLeafMatches[0];
        }

        // Fallback: single partial match on volume. A range file only covers its own range
        var partialMatches = items
            .Where(c => c.VolumeMarker == item.VolumeMarker && !IsRangeMarker(c.ChapterMarker))
            .ToList();
        return partialMatches.Count == 1 ? partialMatches[0] : default;

        bool EmptyOrDefault(string s) =>string.IsNullOrEmpty(s) || IsLooseLeafVolume(s) || IsDefaultChapter(s);
    }

    private T? FindInRange<T>(IList<T> items, IHasPositionMarkers item) where T : IHasPositionMarkers
    {
        if (!float.TryParse(item.ChapterMarker, NumberStyles.Float, CultureInfo.InvariantCulture, out var chapter))
        {
            return default;
        }

        var matches = items
            .Where(c => IsRangeMarker(c.ChapterMarker) && ChapterInRange(c.ChapterMarker, chapter))
            .ToList();

        var sameVolume = matches.Where(c => c.VolumeMarker == item.VolumeMarker).ToList();
        if (sameVolume.Count == 1)
        {
            return sameVolume[0];
        }

        if (matches.Count == 1 && (string.IsNullOrEmpty(item.VolumeMarker) || string.IsNullOrEmpty(matches[0].VolumeMarker)))
        {
            return matches[0];
        }

        return default;

        bool ChapterInRange(string marker, float number)
        {
            return number >= MinNumberFromRange(marker) && number <= MaxNumberFromRange(marker);
        }
    }

    private static bool IsRangeMarker(string marker)
    {
        if (!marker.Contains('-')) return false;
        if (float.TryParse(marker, NumberStyles.Float, CultureInfo.InvariantCulture, out _)) return false;

        var tokens = marker.Split('-', StringSplitOptions.RemoveEmptyEntries);
        return tokens.Length == 2 &&
               float.TryParse(tokens[0], NumberStyles.Float, CultureInfo.InvariantCulture, out _) &&
               float.TryParse(tokens[1], NumberStyles.Float, CultureInfo.InvariantCulture, out _);
    }

    public IEnumerable<T> Sort<T>(IEnumerable<T> items) where T : IHasPositionMarkers
    {
        var groups = items
            .GroupBy(c => c.VolumeMarker)
            .OrderBy(g => GetSortKey(g.Key));

        foreach (var group in groups)
        {
            foreach (var item in group.OrderBy(c => GetSortKey(c.ChapterMarker)))
            {
                yield return item;
            }
        }

        yield break;

        float GetSortKey(string f) => float.TryParse(f, CultureInfo.InvariantCulture, out var result) ? result : float.MaxValue;
    }

    public FileSkipReason? GetSkipReason<T>(IList<T> chapters, IHasPositionMarkers file, bool allowChapters, bool ignoreNonMatched) where T : class, IHasMonitoredStatus
    {
        if (!allowChapters && IsChapter(file)) return FileSkipReason.ChaptersNotAllowed;
        if (chapters.Count == 0) return null;

        var chapter = FindMatch(chapters, file);
        if (chapter == null) return ignoreNonMatched ? FileSkipReason.Unmatched : null;

        return chapter.Status == MonitoredChapterStatus.NotMonitored ? FileSkipReason.NotMonitored : null;
    }


    [GeneratedRegex(SupportedExtensions)]
    private static partial Regex SupportedExtensionsRegex();
}
