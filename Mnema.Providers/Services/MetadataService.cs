using System;
using System.Collections.Generic;
using System.IO.Abstractions;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Serialization;
using Microsoft.Extensions.Logging;
using Mnema.API.Content.Parsing;
using Mnema.API.Metadata;
using Mnema.Common.Exceptions;
using Mnema.Common.Extensions;
using Mnema.Common.Helpers;
using Mnema.Models.DTOs;
using Mnema.Models.DTOs.Content;
using Mnema.Models.Entities;
using Mnema.Models.Enums;
using Mnema.Models.External;
using Mnema.Models.Publication;
using Mnema.Providers.Extensions;

namespace Mnema.Providers.Services;

internal class StringLinkInfoImplementation(string url) : ILinkInfo
{
    public string Url => url;
    public string Language => string.Empty;
}

internal class MetadataService(
    ILogger<MetadataService> logger,
    IEpubMetadataService epubMetadataService,
    IParserService parserService,
    IFileSystem fileSystem) : IMetadataService
{
    private static readonly XmlSerializer XmlSerializer = new(typeof(ComicInfo));

    public ComicInfo? CreateComicInfo(Preferences preferences, DownloadRequestDto request, string title, Series? series,
        Chapter? chapter, string? note = null)
    {
        if (series == null) return null;

        var ci = new ComicInfo
        {
            Series = title,
            LocalizedSeries = series.LocalizedSeries ?? string.Empty,
            Summary = chapter != null ? chapter.Summary.OrNonEmpty(series.Summary) : series.Summary,
            Title = chapter?.Title ?? string.Empty,
        };

        if (note != null)
            ci.Notes = note;

        if (chapter != null)
        {
            if (chapter.VolumeNumber() != null)
                ci.Volume = parserService.EmptyIfLooseLeafVolume(chapter.VolumeMarker);

            ci.Number = chapter.IsOneShot ? "Special" : parserService.EmptyIfDefaultChapter(chapter.ChapterMarker);

            if (!string.IsNullOrEmpty(chapter.Isbn))
                ci.Isbn = chapter.Isbn;
        }

        foreach (var role in Enum.GetValues<PersonRole>())
        {
            var value = string.Join(',', series.People
                .Concat(chapter?.People ?? [])
                .Where(p => p.Roles.Contains(role))
                .DistinctBy(p => p.Name)
                .Select(p => p.Name));

            ci.SetForRole(value, role);
        }

        var allLinks = new List<string>(series.Links);
        if (!string.IsNullOrEmpty(series.RefUrl))
        {
            allLinks.Add(series.RefUrl);
        }

        if (!string.IsNullOrEmpty(chapter?.RefUrl))
        {
            allLinks.Add(chapter.RefUrl);
        }

        ci.Web = CollectLinks(preferences, allLinks);

        var allTags = series.Tags.Concat(chapter?.Tags ?? []).ToList();

        var (genres, tags) = GenerateGenreAndTagLists(preferences, allTags);
        ci.Genre = string.Join(',', genres);
        ci.Tags = string.Join(',', tags);

        var ar = GetAgeRating(preferences, allTags);
        ar = series.AgeRating > ar || ar == null ? series.AgeRating : ar;
        if (ar != null) ci.AgeRating = ar.Value;

        var (count, finished) = GetCount(series);

        if (count == null) return ci;

        ci.Count = count.Value;
        ci.Finished = finished;

        return ci;
    }

    public ComicInfo? ParseComicInfoFromFile(string file)
    {
        if (!fileSystem.File.Exists(file))
            throw new MnemaException("errors.file-not-found", file);

        try
        {
            switch (parserService.ParseFormat(file))
            {
                case Format.Archive:
                    return ParseComicInfoFromArchive(file);
                case Format.Epub:
                    return epubMetadataService.ReadComicInfo(file, CancellationToken.None);
                case Format.Unsupported:
                    break;
                default:
                    throw new ArgumentOutOfRangeException();
            }
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "Failed to parse ComicInfo.xml from {FileName}", file);
            return null;
        }

        return null;
    }

    public async Task WriteComicInfo(ComicInfo comicInfo, string filePath, CancellationToken cancellationToken)
    {
        if (!fileSystem.File.Exists(filePath))
            throw new MnemaException("errors.file-not-found", filePath);

        switch (parserService.ParseFormat(filePath))
        {
            case Format.Archive:
                await WriteComicInfoIntoArchive(comicInfo, filePath, cancellationToken);
                break;
            case Format.Epub:
                await epubMetadataService.WriteComicInfo(comicInfo, filePath, cancellationToken);
                break;
            case Format.Unsupported:
                break;
            default:
                throw new ArgumentOutOfRangeException();
        }
    }

    private static async Task WriteComicInfoIntoArchive(ComicInfo comicInfo, string filePath, CancellationToken cancellationToken)
    {
        await using var archive = await ZipFile.OpenAsync(filePath, ZipArchiveMode.Update, cancellationToken);

        var comicInfoEntry = archive.GetComicInfo();
        comicInfoEntry?.Delete();

        var entry = archive.CreateEntry("ComicInfo.xml", CompressionLevel.Optimal);
        await using var fileStream = await entry.OpenAsync(cancellationToken);
        XmlSerializer.Serialize(fileStream, comicInfo);
    }

    private static ComicInfo? ParseComicInfoFromArchive(string file)
    {
        using var archive = ZipFile.OpenRead(file);

        var comicInfoEntry = archive.GetComicInfo();
        if (comicInfoEntry == null) return null;

        return XmlHelper.Deserialize<ComicInfo>(XmlSerializer, comicInfoEntry.Open());
    }

    private static string CollectLinks(Preferences preferences, List<string> links)
    {
        var filters = preferences.LinkFilters.Where(f => f.Type == LinkFilterType.Hostname).ToList();

        return string.Join(',', links
            .Select(l => new StringLinkInfoImplementation(l))
            .Where(l => LinkFilter.IsAllowed(l, filters))
            .Select(l => l.Url)
        );
    }

    #region Genre and Tags Mappings (Mostly Kavita copied code)

    public (List<string> Genres, List<string> Tags) GenerateGenreAndTagLists(Preferences preferences, List<Tag> allTags, bool applyBlackAndWhiteLists = true)
    {
        var genres = allTags.Where(t => t.IsMarkedAsGenre).Select(t => t.Value).Distinct().ToList();
        var tags = allTags.Where(t => !t.IsMarkedAsGenre).Select(t => t.Value).Distinct().ToList();

        var processedGenres = new List<string>();
        var processedTags = new List<string>();

        var mappings = ApplyFieldMappings(tags, MetadataFieldType.Tag, preferences.MetadataFieldMappings);
        if (mappings.TryGetValue(MetadataFieldType.Tag, out var tagsToTags))
        {
            processedTags.AddRange(tagsToTags);
        }
        if (mappings.TryGetValue(MetadataFieldType.Genre, out var tagsToGenres))
        {
            processedGenres.AddRange(tagsToGenres);
        }

        mappings = ApplyFieldMappings(genres, MetadataFieldType.Genre, preferences.MetadataFieldMappings);
        if (mappings.TryGetValue(MetadataFieldType.Tag, out var genresToTags))
        {
            processedTags.AddRange(genresToTags);
        }
        if (mappings.TryGetValue(MetadataFieldType.Genre, out var genresToGenres))
        {
            processedGenres.AddRange(genresToGenres);
        }

        if (applyBlackAndWhiteLists)
        {
            processedTags = ApplyBlackWhiteList(preferences, MetadataFieldType.Tag, processedTags);
            processedGenres = ApplyBlackWhiteList(preferences, MetadataFieldType.Genre, processedGenres);
        }

        return (processedGenres, processedTags);
    }

    private static Dictionary<MetadataFieldType, List<string>> ApplyFieldMappings(IEnumerable<string> values, MetadataFieldType sourceType, IList<MetadataFieldMappingDto> mappings)
    {
        var result = new Dictionary<MetadataFieldType, List<string>>();

        foreach (var field in Enum.GetValues<MetadataFieldType>())
        {
            result[field] = [];
        }

        foreach (var value in values)
        {
            var matchingMappings = mappings.Where(m =>
                m.SourceType == sourceType &&
                m.SourceValue.ToNormalized().Equals(value.ToNormalized()));

            var keepOriginal = true;

            foreach (var mapping in matchingMappings.Where(mapping => !string.IsNullOrWhiteSpace(mapping.DestinationValue)))
            {
                result[mapping.DestinationType].Add(mapping.DestinationValue);

                // Only keep the original tags if none of the matches want to remove it
                keepOriginal = keepOriginal && !mapping.ExcludeFromSource;
            }

            if (keepOriginal)
            {
                result[sourceType].Add(value);
            }
        }

        // Ensure distinct
        foreach (var key in result.Keys)
        {
            result[key] = result[key].Distinct().ToList();
        }

        return result;
    }

    private static List<string> ApplyBlackWhiteList(Preferences preferences, MetadataFieldType fieldType, List<string> processedStrings)
    {
        var whiteList = preferences.WhiteListedTags.Select(t => t.ToNormalized()).ToList();
        var blackList = preferences.BlackListedTags.Select(t => t.ToNormalized()).ToList();

        return fieldType switch
        {
            MetadataFieldType.Genre => processedStrings.Distinct()
                .Where(g => blackList.Count == 0 || !blackList.Contains(g.ToNormalized()))
                .ToList(),
            MetadataFieldType.Tag => processedStrings.Distinct()
                .Where(g => blackList.Count == 0 || !blackList.Contains(g.ToNormalized()))
                .Where(g => whiteList.Count == 0 || whiteList.Contains(g.ToNormalized()))
                .ToList(),
            _ => throw new ArgumentOutOfRangeException(nameof(fieldType), fieldType, null),
        };
    }

    #endregion

    public AgeRating? GetAgeRating(Preferences preferences, List<Tag> inputTags)
    {
        var ageRatingMappings = preferences.AgeRatingMappings.Select(m => m with
        {
            Tag = m.Tag.ToNormalized()
        }).ToList();

        var (genres, tags) = GenerateGenreAndTagLists(preferences, inputTags, false);
        var allTags = genres.Concat(tags).ToList();

        var ageRatings = allTags
            .Select(GetAgeRatingForTag)
            .WhereNotNull()
            .ToList();

        return ageRatings.Count == 0 ? null : ageRatings.Max();

        AgeRating? GetAgeRatingForTag(string tag)
        {
            var tagValue = tag.ToNormalized();

            var tagAgeRating = ageRatingMappings
                .Where(mapping => mapping.Tag == tagValue)
                .Aggregate(AgeRating.Unknown,
                    (current, mapping) => current > mapping.AgeRating ? current : mapping.AgeRating);

            return tagAgeRating > AgeRating.Unknown ? tagAgeRating : null;
        }
    }

    private static (int?, bool) GetCount(Series? series)
    {
        if (series == null) return (null, false);

        if (series.Status != PublicationStatus.Completed) return (null, false);

        if (series.TranslationStatus != null && series.TranslationStatus != PublicationStatus.Completed)
            return (null, false);

        var chapterNumbers = series.Chapters.Select(c => c.ChapterNumber()).WhereNotNull().ToList();
        var volumeNumbers = series.Chapters.Select(c => c.VolumeNumber()).WhereNotNull().ToList();

        var highestChapter = chapterNumbers.Count == 0 ? null : chapterNumbers.Max();
        var highestVolume = volumeNumbers.Count == 0 ? null : volumeNumbers.Max();

        if (series.HighestVolumeNumber != null)
        {
            if (series.HighestChapterNumber == null)
                return ((int?)series.HighestVolumeNumber, series.HighestVolumeNumber.SafeEquals(highestVolume));

            var everythingDownloaded = series.HighestVolumeNumber.SafeEquals(highestVolume) && series.HighestChapterNumber.SafeEquals(highestChapter);
            return ((int?)series.HighestVolumeNumber, everythingDownloaded);
        }

        if (series.HighestChapterNumber != null)
            return ((int?)series.HighestChapterNumber, series.HighestChapterNumber.SafeEquals(highestChapter));

        if (highestVolume != null) return ((int?)highestVolume, true);

        if (highestChapter != null) return ((int?)highestChapter, true);

        return (null, false);
    }
}
