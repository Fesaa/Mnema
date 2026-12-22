using System.Collections.Generic;
using System.Text.RegularExpressions;
using Mnema.Models.Enums;
using Mnema.Models.Publication;

namespace Mnema.API.Content.Parsing;

public interface IParserService
{
    Regex FileExtensionsForFormat(Format format);

    string ParseSeries(string filename, ContentFormat type);
    /// <summary>
    /// To be used in conjugation with <see cref="ParseSeries"/> in case JA | EN is used
    /// </summary>
    /// <param name="series"></param>
    /// <returns></returns>
    List<string> ParseSeriesCollection(string series);
    string ParseVolume(string filename, ContentFormat type);
    string ParseChapter(string filename, ContentFormat type);
    bool IsDefaultChapter(string? chapterNumber);
    string EmptyIfDefaultChapter(string? val);
    bool IsLooseLeafVolume(string? volumeNumber);
    string EmptyIfLooseLeafVolume(string? volumeNumber);
    bool IsChapter(IHasPositionMarkers item);
    bool Covers(IHasPositionMarkers file, IHasPositionMarkers other);
    bool CoversFileOf<T>(IEnumerable<T> chapters, T chapter, IHasPositionMarkers file) where T : IHasFilePath;
    bool IsCoverImage(string filename);
    bool IsImage(string filePath);
    bool IsSupportedFile(string filePath);
    bool HasBlacklistedFolderInPath(string path);
    float MinNumberFromRange(string range);
    float MaxNumberFromRange(string range);
    ParseResult FullParse(string input, ContentFormat type);
    Format ParseFormat(string filePath);

    T? FindMatch<T>(IList<T> items, IHasPositionMarkers item, bool allowPartialVolumeMatch = true) where T : IHasPositionMarkers;
    IEnumerable<T> Sort<T>(IEnumerable<T> items) where T : IHasPositionMarkers;
}

public record NumberRange(string Value, float MinNumber, float MaxNumber);

public sealed record ParseResult(string Input, List<string> Series, NumberRange Volume, NumberRange Chapter)
    : IHasPositionMarkers
{
    public string VolumeMarker => Volume.Value;
    public string ChapterMarker => Chapter.Value;

    public override string ToString()
    {
        var seriesName = Series.Count > 0 ? string.Join(" ", Series) : "<No Series>";
        return $"ParseResult[{seriesName} | Vol. {Volume.Value} | Ch. {Chapter.Value}]";
    }
}
