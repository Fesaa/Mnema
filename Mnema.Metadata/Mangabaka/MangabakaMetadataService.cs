using System.Diagnostics;
using System.Globalization;
using System.Net;
using Kavita.AniListNet;
using Lucene.Net.Analysis;
using Lucene.Net.Analysis.TokenAttributes;
using Lucene.Net.Index;
using Lucene.Net.QueryParsers.Classic;
using Lucene.Net.Search;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Mnema.API.Data;
using Mnema.API.Metadata;
using Mnema.Common;
using Mnema.Common.Exceptions;
using Mnema.Common.Extensions;
using Mnema.Common.StringFormatter;
using Mnema.Models.DTOs;
using Mnema.Models.DTOs.Content;
using Mnema.Models.DTOs.External;
using Mnema.Models.Entities;
using Mnema.Models.Entities.Content;
using Mnema.Models.Enums;
using Mnema.Models.Publication;

namespace Mnema.Metadata.Mangabaka;

internal class MangabakaMetadataService(
    ILogger<MangabakaMetadataService> logger,
    IUnitOfWork unitOfWork,
    MangabakaDbContext ctx,
    [FromKeyedServices(key: MetadataProvider.Mangabaka)] SearcherManager searcherManager,
    IHttpClientFactory httpClientFactory,
    IDistributedCache cache,
    AniClient aniClient
): IMangabakaMetadataService
{
    private HttpClient HttpClient => httpClientFactory.CreateClient(nameof(MetadataProvider.Mangabaka));

    private static readonly DistributedCacheEntryOptions CollectionCacheOptions = new()
    {
        AbsoluteExpirationRelativeToNow = TimeSpan.FromDays(7)
    };

    private static readonly DistributedCacheEntryOptions BannerCacheOptions = new()
    {
        AbsoluteExpirationRelativeToNow = TimeSpan.FromDays(7)
    };

    private static readonly DistributedCacheEntryOptions WorksCacheOptions = new()
    {
        AbsoluteExpirationRelativeToNow = TimeSpan.FromDays(1)
    };

    public async Task<PagedList<MetadataSearchResult>> Search(MetadataSearchDto search, PaginationParams paginationParams,
        CancellationToken cancellationToken)
    {
        var sw = Stopwatch.StartNew();

        var searcher = searcherManager.Acquire();
        try
        {
            var query = BuildSearchQuery(CreateParser(), search);

            var hitsToFetch = (paginationParams.PageNumber + 1) * paginationParams.PageSize;
            var topDocs = searcher.Search(query, hitsToFetch);

            logger.LogTrace("Search for {@SearchOptions} - {Query} took {Elapsed}, found {Total} items - {@Pagination}",
                search, query, sw.Elapsed.ToReadableString(), topDocs.TotalHits, paginationParams);

            var scoreDocs = topDocs.ScoreDocs;
            var totalHits = topDocs.TotalHits;

            var results = scoreDocs
                .Skip(paginationParams.PageNumber * paginationParams.PageSize)
                .Take(paginationParams.PageSize)
                .ToDictionary(d => int.Parse(searcher.Doc(d.Doc).Get(MangabakaFields.Id)), d => d.Score);

            var seriesData = await ctx.Series
                .WithMetadata()
                .Where(s => results.Keys.Contains(s.Id))
                .ToListAsync(cancellationToken);

            var monitoredSeriesById = await unitOfWork.MonitoredSeriesRepository
                .GetIdsByMangaBakaIds(seriesData.Select(s => s.Id.ToString()).ToList(), cancellationToken);

            var preferences = await unitOfWork.SettingsRepository.GetPreferencesAsync(cancellationToken);
            var metadataPreferences = await unitOfWork.MetadataProviderSettingsRepository.GetMetadataProviderSettings(MetadataProvider.Mangabaka, cancellationToken);

            var sortedResults = seriesData
                .OrderByDescending(s => results[s.Id])
                .Select(s => ConvertToSeries(s, monitoredSeriesById.GetValueOrDefault(s.Id.ToString()) ?? [], metadataPreferences, preferences, []))
                .ToList();

            return new PagedList<MetadataSearchResult>(sortedResults, totalHits, paginationParams.PageNumber, paginationParams.PageSize);
        }
        finally
        {
            searcherManager.Release(searcher);
        }
    }

    internal static MultiFieldQueryParser CreateParser()
    {
        return new MultiFieldQueryParser(MangabakaScheduler.Version, MangabakaFields.TitleFields, MangabakaFields.PerFieldAnalyzer())
        {
            AllowLeadingWildcard = true,
            DefaultOperator = Operator.OR,
        };
    }

    private static List<string> TokenizeWithAnalyzer(Analyzer analyzer, string field, string text)
    {
        var tokens = new List<string>();
        using var tokenStream = analyzer.GetTokenStream(field, text);
        var termAttr = tokenStream.GetAttribute<ICharTermAttribute>();

        tokenStream.Reset();
        while (tokenStream.IncrementToken())
        {
            tokens.Add(termAttr.ToString());
        }
        tokenStream.End();

        return tokens;
    }

    internal static BooleanQuery BuildSearchQuery(MultiFieldQueryParser parser, MetadataSearchDto search,
        ContentFormat? contentFormat = null)
    {
        var query = new BooleanQuery();

        if (contentFormat != null)
        {
            var typeQuery = new BooleanQuery();
            foreach (var type in Enum.GetValues<MangabakaType>().Where(t => IsCompatible(t, contentFormat.Value)))
            {
                typeQuery.Add(new TermQuery(new Term(MangabakaFields.Type, type.GetEnumMemberValue())), Occur.SHOULD);
            }

            query.Add(typeQuery, Occur.MUST);
        }

        query.Add(BuildTitleQuery(parser, search), Occur.MUST);

        return query;
    }

    private static BooleanQuery BuildTitleQuery(MultiFieldQueryParser parser, MetadataSearchDto search)
    {
        var query = new BooleanQuery();

        var isCjk = search.Query.Any(c => c >= 0x3000 && c <= 0xD7A3);
        if (isCjk)
        {
            var exactQuery = parser.Parse(QueryParserBase.Escape(search.Query.Trim()));
            exactQuery.Boost = 10;

            query.Add(exactQuery, Occur.SHOULD);
            return query;
        }

        var trimmed = search.Query.Trim().ToLowerInvariant();

        var analyzer = MangabakaFields.PerFieldAnalyzer();
        var terms = TokenizeWithAnalyzer(analyzer, MangabakaFields.Title, trimmed)
            .Select(QueryParserBase.Escape)
            .ToList();

        // Exact match, big boost
        var phraseQuery = new PhraseQuery { Boost = 10 };
        foreach (var term in terms.Where(t => !string.IsNullOrEmpty(t)))
        {
            phraseQuery.Add(new Term(MangabakaFields.Title, term));
        }
        query.Add(phraseQuery, Occur.SHOULD);

        // Fuzzy match, some spelling mistakes, medium boost
        var fuzzyBool = new BooleanQuery { Boost = 3 };
        foreach (var term in terms)
        {
            var maxEdits = term.Length > 5 ? 2 : 1;
            var fuzzy = new FuzzyQuery(new Term(MangabakaFields.Title, term), maxEdits);
            fuzzyBool.Add(fuzzy, Occur.SHOULD);
        }
        query.Add(fuzzyBool, Occur.SHOULD);

        // Wildcard terms match, no boost
        var termsQuery = new BooleanQuery();
        foreach (var term in terms)
            termsQuery.Add(new WildcardQuery(new Term(MangabakaFields.Title, $"{term}*")), Occur.MUST);
        query.Add(termsQuery, Occur.SHOULD);

        return query;
    }

    public async Task<Series?> GetSeries(string externalId, MetadataBag metadata, CancellationToken ct)
    {
        if (!int.TryParse(externalId, out var seriesId))
            return null;

        var preferences = await unitOfWork.SettingsRepository.GetPreferencesAsync(ct);
        var metadataPreferences = await unitOfWork.MetadataProviderSettingsRepository.GetMetadataProviderSettings(MetadataProvider.Mangabaka, ct);

        var resolvedId = await ResolveMergedId(seriesId, ct);

        var series = await ctx.Series.WithMetadata().FirstOrDefaultAsync(s => s.Id == resolvedId, ct);
        if (series == null) return null;

        // Monitored series may still be linked to the id from before the merge
        var monitoredSeriesById = await unitOfWork.MonitoredSeriesRepository
            .GetIdsByMangaBakaIds([.. new[] { seriesId, resolvedId }.Distinct().Select(id => id.ToString())], ct);
        var monitoredSeriesIds = monitoredSeriesById.Values.SelectMany(ids => ids).ToList();

        var collectionId = metadata.GetKey(RequestConstants.MangaBakaCollectionIdKey);

        List<Chapter> chapters = [];
        if (metadataPreferences.Chapters)
        {
            // The volumes of a collection get in the way when downloading separate chapters
            var autoSelect = !metadata.GetKey(RequestConstants.AllowChapterDownloads);
            chapters = await GetChapters(series, metadataPreferences, collectionId, autoSelect, ct);
        }

        var result = ConvertToSeries(series, monitoredSeriesIds, metadataPreferences, preferences, chapters);
        result.BackgroundUrl = await GetBannerUrl(series, ct);

        return result;
    }

    /// <summary>
    /// Follows a merge to the series that is kept, returns the id as is when the series was never merged
    /// </summary>
    private async Task<int> ResolveMergedId(int seriesId, CancellationToken cancellationToken)
    {
        return await ctx.MergedSeries
            .Where(m => m.Id == seriesId)
            .Select(m => (int?) m.MergedWith)
            .FirstOrDefaultAsync(cancellationToken) ?? seriesId;
    }

    private async Task<List<Chapter>> GetChapters(MangabakaSeries series, MetadataProviderSettings settings,
        string? linkedCollectionId, bool autoSelect, CancellationToken cancellationToken)
    {
        if (!UsesCollection(linkedCollectionId, autoSelect))
            return [];

        var collections = await GetCollections(series.Id, cancellationToken);
        var collection = SelectCollection(collections,
            settings.GetKey(MangaBakaMetadataConfiguration.CollectionMedium), series.NativeLanguage, linkedCollectionId, autoSelect);

        if (collection == null)
            return [];

        var works = await GetWorks(collection.Id, cancellationToken);

        return ToChapters(works, collection);
    }

    private async Task<List<MangabakaCollection>> GetCollections(int seriesId, CancellationToken cancellationToken)
    {
        var collections = new List<MangabakaCollection>();
        var pagination = new Pagination
        {
            Next = $"/v1/series/{seriesId}/collections?page=1&limit=50"
        };

        while (!string.IsNullOrEmpty(pagination?.Next))
        {
            var response = await HttpClient.GetCachedAsync<PaginatedResponse<MangabakaCollection>>(pagination.Next,
                cache, CollectionCacheOptions, cancellationToken, cacheKeyVersion: "v2");

            if (response.IsErr)
            {
                logger.LogWarning("Failed to load Mangabaka collections for series {SeriesId}: {Error}", seriesId,
                    response.Error?.Message);
                return collections;
            }

            var paginatedResponse = response.Unwrap();
            if (paginatedResponse.Status != 200)
            {
                logger.LogWarning("Failed to load Mangabaka collections for series {SeriesId}: {Status} - {Reason}",
                    seriesId, paginatedResponse.Status, paginatedResponse.Reason);
                return collections;
            }

            if (paginatedResponse.Data != null)
                collections.AddRange(paginatedResponse.Data);

            pagination = paginatedResponse.Pagination;

            if (!string.IsNullOrEmpty(pagination?.Next))
                await Task.Delay(100, cancellationToken);
        }

        return collections;
    }

    public async Task<List<MangabakaCollectionDto>> GetCollections(string externalId, CancellationToken cancellationToken)
    {
        if (!int.TryParse(externalId, out var seriesId))
            return [];

        var collections = await GetCollections(seriesId, cancellationToken);

        return collections
            .Select(c => new MangabakaCollectionDto
            {
                Id = c.Id,
                SeriesId = c.SeriesId,
                Title = c.Title,
                Type = c.Type,
                Medium = c.Medium,
                CountMain = c.CountMain,
                CountExtra = c.CountExtra,
                CountOther = c.CountOther,
                LanguageIso = c.Language?.Iso,
                PublisherName = c.Publisher?.Name,
            })
            .ToList();
    }

    private async Task<List<MangabakaWork>> GetWorks(string collectionId, CancellationToken cancellationToken)
    {
        var response = await HttpClient.GetCachedAsync<MangabakaCollectionFullResponse>(
            $"/v1/collections/{collectionId}/full", cache, WorksCacheOptions, cancellationToken);

        if (response.IsErr)
        {
            logger.LogWarning("Failed to load Mangabaka works for collection {CollectionId}: {Error}", collectionId,
                response.Error?.Message);
            return [];
        }

        var fullResponse = response.Unwrap();
        if (fullResponse.Status != 200)
        {
            logger.LogWarning("Failed to load Mangabaka works for collection {CollectionId}: {Status}", collectionId,
                fullResponse.Status);
            return [];
        }

        return fullResponse.Data?.Works ?? [];
    }

    private static bool UsesCollection(string? linkedCollectionId, bool autoSelect)
        => linkedCollectionId != MonitoredSeries.NoMangaBakaCollection && (autoSelect || !string.IsNullOrEmpty(linkedCollectionId));

    internal static MangabakaCollection? SelectCollection(IEnumerable<MangabakaCollection> collections,
        MangabakaCollectionMedium medium, string? nativeLanguage, string? linkedCollectionId = null, bool autoSelect = true)
    {
        if (!UsesCollection(linkedCollectionId, autoSelect))
            return null;

        var collectionList = collections.ToList();

        if (!string.IsNullOrEmpty(linkedCollectionId))
        {
            var linked = collectionList
                .FirstOrDefault(c => c.Id == linkedCollectionId && c.CountMain + c.CountExtra + c.CountOther > 0);

            if (linked != null)
                return linked;
        }

        if (!autoSelect)
            return null;

        return collectionList
            .Where(c => c.CountMain + c.CountExtra + c.CountOther > 0)
            .OrderBy(c => MediumRank(c.Medium, medium))
            .ThenBy(c => TypeRank(c.Type))
            .ThenBy(c => LanguageRank(c.Language?.Iso, nativeLanguage))
            .ThenByDescending(c => c.CountMain + c.CountExtra + c.CountOther)
            .FirstOrDefault();
    }

    internal static List<Chapter> ToChapters(IEnumerable<MangabakaWork> works, MangabakaCollection collection)
    {
        var chapters = works
            .Select(work => ToChapter(work, collection))
            .ToList();

        // Mangabaka can number the only volume 0, it's a standalone book and shouldn't be named Vol. 0
        if (chapters is [{ VolumeMarker: "0", ChapterMarker: "" } onlyVolume])
            onlyVolume.VolumeMarker = string.Empty;

        return chapters;
    }

    internal static Chapter ToChapter(MangabakaWork work, MangabakaCollection collection)
    {
        var volumeMarker = collection.Type switch
        {
            "volume" => work.SequenceString ?? string.Empty,
            "chapter" => work.PartOfVolume ?? string.Empty,
            "one-shot" => string.Empty,
            _ => work.PartOfVolume ?? work.SequenceString ?? string.Empty,
        };

        var chapterMarker = collection.Type == "chapter" ? work.SequenceString ?? string.Empty : string.Empty;

        var image = work.Images?.FirstOrDefault(i => i.Type == "volume");
        var imageFormat = image?.Image?.RawImage?.Format;

        return new Chapter
        {
            Id = work.Id,
            Title = work.SubTitle ?? string.Empty,
            Summary = work.Description?.Desc ?? string.Empty,
            VolumeMarker = volumeMarker,
            ChapterMarker = chapterMarker,
            SortOrder = work.SequenceNumeric,
            ReleaseDate = work.ReleaseDate is { } releaseDate
                ? DateTime.SpecifyKind(releaseDate.ToDateTime(TimeOnly.MinValue), DateTimeKind.Utc)
                : null,
            CoverUrl = image?.Image?.RawImage?.Url,
            CoverFileFormat = string.IsNullOrEmpty(imageFormat) ? null : "." + imageFormat,
            Isbn = work.Identifiers?.FirstOrDefault(i => i.Name == "isbn")?.Id,
            Tags = [],
            People = [],
            TranslationGroups = [],
        };
    }

    private static int MediumRank(string? medium, MangabakaCollectionMedium preference)
    {
        var isPhysical = medium is "paperback" or "hardcover";
        var isDigital = medium == "digital";

        return preference switch
        {
            MangabakaCollectionMedium.PreferPhysical when isPhysical => 0,
            MangabakaCollectionMedium.PreferPhysical when isDigital => 1,
            MangabakaCollectionMedium.PreferDigital when isDigital => 0,
            MangabakaCollectionMedium.PreferDigital when isPhysical => 1,
            MangabakaCollectionMedium.Any => 0,
            _ => 2,
        };
    }

    private static int TypeRank(string? type)
    {
        return type switch
        {
            "volume" => 0,
            "chapter" => 1,
            "one-shot" => 2,
            _ => 3,
        };
    }

    private static int LanguageRank(string? language, string? nativeLanguage)
    {
        if (string.Equals(language, "en", StringComparison.OrdinalIgnoreCase))
            return 0;

        if (!string.IsNullOrEmpty(nativeLanguage) &&
            string.Equals(language, nativeLanguage, StringComparison.OrdinalIgnoreCase))
            return 1;

        return 2;
    }

    public async Task<List<Cover>> GetCovers(string externalId, CancellationToken cancellationToken)
    {
        if (!int.TryParse(externalId, out var seriesId))
            return [];

        seriesId = await ResolveMergedId(seriesId, cancellationToken);

        var series = await ctx.Series.Include(s => s.Titles).FirstOrDefaultAsync(s => s.Id == seriesId, cancellationToken);
        if (series == null) return [];

        List<MangabakaCover> covers = [];

        var pagination = new Pagination
        {
            Next = $"/v1/series/{seriesId}/images?page=1&limit=50"
        };

        while (!string.IsNullOrEmpty(pagination?.Next))
        {
            var response = await HttpClient.GetCachedAsync<PaginatedResponse<MangabakaCover>>(pagination.Next,
                cache, cancellationToken: cancellationToken);

            if (response.IsErr)
                throw new MnemaException(response.Error, "errors.providers.covers-failed", response.Error?.Message);

            var paginatedResponse = response.Unwrap();

            if (paginatedResponse.Status != 200)
                throw new MnemaException("errors.providers.covers-status-failed", paginatedResponse.Status, paginatedResponse.Reason);

            pagination = paginatedResponse.Pagination;

            if (paginatedResponse.Data != null)
                covers.AddRange(paginatedResponse.Data.Where(cover => cover.Type == "volume"));

            if (!string.IsNullOrEmpty(pagination?.Next))
                await Task.Delay(100, cancellationToken);
        }

        var languages = series.Titles
            .Where(t => t.Traits.Contains("native"))
            .Select(t => t.Language)
            .Distinct().ToList();

        return covers.GroupBy(c => c.Type + c.Index).Select(g =>
        {
            var preferredCover = g
                .OrderByDescending(cover => cover.Language == "en")
                .ThenByDescending(cover => languages.Contains(cover.Language))
                .FirstOrDefault();

            if (preferredCover == null)
                return null;

            return new Cover
            {
                Extension = preferredCover.Image.RawImage.Format,
                Url = preferredCover.Image.RawImage.Url,
                Volume = preferredCover.Index,
            };
        }).WhereNotNull().ToList();
    }

    private async Task<string?> GetBannerUrl(MangabakaSeries series, CancellationToken cancellationToken)
    {
        if (!int.TryParse(series.SourceId(MangabakaSource.Anilist), out var aniListId))
            return null;

        var cacheKey = $"anilist-banner-{aniListId}";
        var cached = await cache.GetStringAsync(cacheKey, cancellationToken);
        if (cached != null)
        {
            return cached.Length == 0 ? null : cached;
        }

        string? banner = null;
        try
        {
            var media = await aniClient.GetMediaAsync(aniListId).WaitAsync(cancellationToken);
            banner = media.BannerImageUrl?.ToString();
        }
        catch (AniException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            // Saved below
        }
        catch (AniException ex) when (ex.StatusCode == HttpStatusCode.Unauthorized)
        {
            logger.LogError(ex, "AniList refused the configured token (Authentication:AniList), it may have expired");
            return null;
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Failed to get the AniList banner of {AniListId}", aniListId);
            return null;
        }

        await cache.SetStringAsync(cacheKey, banner ?? string.Empty, BannerCacheOptions, cancellationToken);
        return banner;
    }

    internal static MetadataSearchResult ConvertToSeries(MangabakaSeries series, List<Guid> monitoredSeriesIds, MetadataProviderSettings settings, Preferences preferences, IList<Chapter> chapters)
    {
        // Only the original and English publishers
        var publishers = series.Publishers
            .Where(p => p.Publisher != null && p.Language != null &&
                        (p.Language == series.OriginalLanguage || p.Language == "en"))
            .Select(p => Person.Create(p.Publisher!.Name, PersonRole.Publisher));
        var writers = series.Authors?
            .Select(p => Person.Create(p, PersonRole.Writer)) ?? [];
        var artists = series.Artists?
            .Select(p => Person.Create(p, PersonRole.Colorist)) ?? [];

        var contentRating = series.Tags
            .Select(t => t.Tag.ContentRating)
            .Append(series.ContentRating)
            .Max();

        var knownVolumes = ParseCount(series.FinalVolume);
        var knownChapters = ParseCount(series.TotalChapters);

        return new MetadataSearchResult
        {
            Id = series.Id.ToString(),
            MonitoredSeriesId = monitoredSeriesIds,
            Title = FindTitleByPriority(series, settings.GetKey(MangaBakaMetadataConfiguration.SeriesNameLanguagePriority).ToList()),
            LocalizedSeries = FindTitleByPriority(series, settings.GetKey(MangaBakaMetadataConfiguration.LocalizedSeriesNameLanguagePriority).ToList(), true),
            Summary = series.Description ?? string.Empty,
            Status = FromMangabakaPublicationStatus(series.Status),
            RefUrl = $"https://mangabaka.org/{series.Id}",
            Tags = series.Tags
                .Where(t => t.Weight < settings.GetKey(MangaBakaMetadataConfiguration.MinimumTagWeight))
                .Select(t => new Tag(t.Tag.Name, t.Tag.IsGenre))
                .ToList(),
            AgeRating = FromMangaBakaContentRating(contentRating),
            People = publishers.Concat(writers).Concat(artists).ToList(),
            Links = CollectLinks(series, preferences),
            CoverUrl = CoverUrl(series.CoverUrlTemplate),
            Year = series.StartDate?.Year,
            HighestVolumeNumber = series.Status.HasFinalCount() ? knownVolumes : null,
            // Releases by volume never reach the chapter count, so it is only final when there are no volumes
            HighestChapterNumber = series.Status.HasFinalCount() && knownVolumes == null ? knownChapters : null,
            KnownVolumes = knownVolumes,
            KnownChapters = knownChapters,
            Chapters = chapters,
            ContentFormat = ContentFormatOf(series),
        };
    }

    /// <summary>
    /// Null when missing or not positive
    /// </summary>
    private static float? ParseCount(double? value) => value > 0 ? (float) value : null;

    // Mangabaka only serves a fixed set of widths, others are not found
    private const string CoverWidth = "960";
    private const string CoverFormat = "jpg";

    private static string? CoverUrl(string? template)
    {
        return template?
            .Replace("{width}", CoverWidth)
            .Replace("{format}", CoverFormat);
    }

    private static ContentFormat? ContentFormatOf(MangabakaSeries series) => ContentFormatOf(series.Type);

    private static ContentFormat? ContentFormatOf(MangabakaType type)
    {
        return type switch
        {
            MangabakaType.Manga or MangabakaType.Manhua or MangabakaType.Manhwa => ContentFormat.Manga,
            MangabakaType.Novel => ContentFormat.LightNovel,
            _ => null
        };
    }

    private static bool IsCompatible(MangabakaType type, ContentFormat contentFormat)
    {
        var wanted = contentFormat switch
        {
            ContentFormat.Book => ContentFormat.LightNovel,
            ContentFormat.Comic => ContentFormat.Manga,
            _ => contentFormat,
        };

        return ContentFormatOf(type) is not { } format || format == wanted;
    }

    public async Task<int?> FindMangabakaSeries(int? aniListId, string? malId, CancellationToken cancellationToken)
    {
        var aniListSourceId = aniListId?.ToString(CultureInfo.InvariantCulture);
        if (aniListSourceId == null && malId == null) return null;

        return await ctx.Sources
            .Where(s => (aniListSourceId != null && s.Provider == MangabakaSource.Anilist && s.Id == aniListSourceId) ||
                        (malId != null && s.Provider == MangabakaSource.MyAnimeList && s.Id == malId))
            // AniList first
            .OrderBy(s => s.Provider)
            .ThenBy(s => s.SeriesId)
            .Select(s => (int?) s.SeriesId)
            .FirstOrDefaultAsync(cancellationToken);
    }

    // How many of the best search hits are checked for an exact title
    private const int TitleGuessCandidates = 10;

    public async Task<int?> FindMangabakaSeriesByTitle(string title, ContentFormat? contentFormat, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(title)) return null;

        var searcher = searcherManager.Acquire();
        List<int> ids;
        try
        {
            var query = BuildSearchQuery(CreateParser(), new MetadataSearchDto(title), contentFormat);

            ids = searcher.Search(query, TitleGuessCandidates).ScoreDocs
                .Select(d => int.Parse(searcher.Doc(d.Doc).Get(MangabakaFields.Id)))
                .ToList();
        }
        finally
        {
            searcherManager.Release(searcher);
        }

        if (ids.Count == 0) return null;

        var candidates = await ctx.Series
            .Include(s => s.Titles)
            .Where(s => ids.Contains(s.Id))
            .ToListAsync(cancellationToken);

        return PickExactTitleMatch(candidates, title);
    }

    /// <summary>
    /// The series with a title equal to <paramref name="title"/>, if there is exactly one. Wrongly linking a series
    /// is worse than not linking, so when in doubt there is no match.
    /// </summary>
    internal static int? PickExactTitleMatch(IEnumerable<MangabakaSeries> candidates, string title)
    {
        var normalized = title.ToNormalized();
        if (string.IsNullOrEmpty(normalized)) return null;

        var matches = candidates
            .Where(s => s.Titles.Any(t => t.Title.ToNormalized() == normalized))
            .ToList();

        return matches.Count == 1 ? matches[0].Id : null;
    }

    public IStringFormatter<string> NativeLanguageFormatter => NativeLanguagePlaceholder;

    private static readonly StringFormatter<string> NativeLanguagePlaceholder = new StringFormatter<string>()
        .WithVariable("Native", s => s);

    internal static List<string> CollectLinks(MangabakaSeries series, Preferences preferences)
    {
        var nativeLanguage = series.NativeLanguage;

        // Resolve {Native} into copies instead of the preference itself: one Preferences instance is shared
        // by every series in a search, so rewriting the value would pin the filter to the first series seen.
        var filters = preferences.LinkFilters
            .Select(f => f.Type == LinkFilterType.Language && !string.IsNullOrEmpty(nativeLanguage)
                ? new LinkFilter(f.Mode, f.Type, NativeLanguagePlaceholder.Apply(f.Value, nativeLanguage))
                : f)
            .ToList();

        var links = series.Links
            .Where(link => LinkFilter.IsAllowed(link, filters))
            .Select(link => link.Url)
            .ToList();

        AddSourceLink(MangabakaSource.Anilist, "anilist.co", "manga");
        AddSourceLink(MangabakaSource.MyAnimeList, "myanimelist.net", "manga");
        AddSourceLink(MangabakaSource.MangaUpdates, "www.mangaupdates.com", "series");

        return links;

        void AddSourceLink(string provider, string hostname, string path)
        {
            var id = series.SourceId(provider);
            if (!string.IsNullOrEmpty(id) && LinkFilter.IsHostnameAllowed(hostname, filters))
                links.Add($"https://{hostname}/{path}/{id}");
        }
    }

    /// <summary>
    /// Resolves the title based on a comma-separated language priority list.
    /// Example setting string: "en, {Native}, ja-latn, fr"
    /// </summary>
    public static string FindTitleByPriority(MangabakaSeries series, List<string> priorities, bool isLocalized = false)
    {
        var titles = series.Titles;
        if (titles.Count == 0) return string.Empty;

        if (priorities.Count == 0)
        {
            return isLocalized ? titles.FindBestNativeTitle() : titles.FindBestTitle();
        }

        var nativeLanguage = series.NativeLanguage;
        if (!string.IsNullOrEmpty(nativeLanguage))
            priorities = priorities.Select(p => NativeLanguagePlaceholder.Apply(p, nativeLanguage)).ToList();

        foreach (var priority in priorities)
        {
            var matchingTitle = titles
                .Where(t => string.Equals(t.Language, priority, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(t => t.IsPrimary)
                .FirstOrDefault();

            if (matchingTitle != null)
            {
                return matchingTitle.Title;
            }
        }

        return isLocalized ? titles.FindBestNativeTitle() : titles.FindBestTitle();
    }

    private static PublicationStatus FromMangabakaPublicationStatus(MangabakaPublicationStatus publicationStatus)
    {
        return publicationStatus switch
        {
            MangabakaPublicationStatus.Completed => PublicationStatus.Completed,
            MangabakaPublicationStatus.Releasing => PublicationStatus.Ongoing,
            MangabakaPublicationStatus.Cancelled => PublicationStatus.Cancelled,
            MangabakaPublicationStatus.Hiatus => PublicationStatus.Paused,
            MangabakaPublicationStatus.Upcoming => PublicationStatus.Ongoing, // Close enough
            MangabakaPublicationStatus.Unknown => PublicationStatus.Unknown,
            _ => throw new ArgumentOutOfRangeException(nameof(publicationStatus), publicationStatus, null)
        };
    }

    private static AgeRating FromMangaBakaContentRating(MangabakaContentRating contentRating)
    {
        return contentRating switch
        {
            MangabakaContentRating.Safe => AgeRating.Everyone,
            MangabakaContentRating.Suggestive => AgeRating.Mature15Plus,
            MangabakaContentRating.Erotica => AgeRating.Mature17Plus,
            MangabakaContentRating.Pornographic => AgeRating.R18Plus,
            _ => throw new ArgumentOutOfRangeException(nameof(contentRating), contentRating, null)
        };
    }
}
