using System.Globalization;
using Microsoft.Extensions.Logging;
using Mnema.API.Data;
using Mnema.API.Metadata;
using Mnema.Common;
using Mnema.Common.Extensions;
using Mnema.Metadata.Extensions;
using Mnema.Metadata.Hardcover.Generated;
using Mnema.Models.DTOs;
using Mnema.Models.DTOs.External;
using Mnema.Models.Entities;
using Mnema.Models.Enums;
using Mnema.Models.Publication;
using StrawberryShake;
using BookEdition = Mnema.Metadata.Hardcover.Generated.IGetSeriesBySlug_Series_BookSeries_Book_Editions;

namespace Mnema.Metadata.Hardcover;

public class HardcoverMetadataService(
    ILogger<HardcoverMetadataService> logger,
    IUnitOfWork unitOfWork,
    IHardcoverClient hardcoverClient
    ): IMetadataProviderService, IBookMetadataProviderService
{
    private const string HardcoverBaseUrl = "https://hardcover.app";

    public async Task<PagedList<MetadataSearchResult>> Search(MetadataSearchDto search, PaginationParams paginationParams, CancellationToken cancellationToken)
    {
        if (search.Kind == MetadataKind.Book)
            return await SearchBooks(search, paginationParams, cancellationToken);

        var page = paginationParams.PageNumber + 1;
        var perPage = paginationParams.PageSize;

        var searchResponse = await hardcoverClient.SearchSeries.ExecuteAsync(
            search.Query,
            page,
            perPage,
            cancellationToken);

        searchResponse.EnsureNoErrors();

        var searchData = searchResponse.Data?.Search;
        if (searchData?.Results == null)
        {
            return new PagedList<MetadataSearchResult>([], 0, paginationParams.PageNumber, perPage);
        }

        var seriesIds = searchData.Results?.GetProperty("hits").EnumerateArray()
            .Select(h => int.TryParse(h.GetProperty("document").GetProperty("id").GetString(), out var result) ? result : 0)
            .Where(i => i > 0)
            .ToList() ?? [];

        if (seriesIds.Count == 0)
        {
            return new PagedList<MetadataSearchResult>([], 0, (searchData.Page ?? 1) - 1, perPage);
        }

        var settings = await unitOfWork.MetadataProviderSettingsRepository
            .GetMetadataProviderSettings(MetadataProvider.Hardcover, cancellationToken);

        var (bookFilter, editionFilter) = EditionFilters(settings.GetKey(HardcoverMetadataConfiguration.EditionLanguages).ToList());

        var seriesResponse = await hardcoverClient.GetSeriesByIds.ExecuteAsync(seriesIds, bookFilter, editionFilter, cancellationToken);
        seriesResponse.EnsureNoErrors();

        var seriesList = seriesResponse.Data?.Series ?? [];

        var monitoredSeriesById = (await unitOfWork.MonitoredSeriesRepository
            .GetByHardcoverIds(seriesIds.Select(id => id.ToString()).ToList(), cancellationToken))
            .GroupBy(s => s.HardcoverId)
            .ToDictionary(s => s.Key, s => s.Select(m => m.Id).ToList());

        var seriesResults = seriesList
            .Select(s => ConvertFromHardcoverSeries(settings, s, monitoredSeriesById));

        return new PagedList<MetadataSearchResult>(
            seriesResults,
            seriesList.Count,
            (searchData.Page ?? 1) - 1,
            perPage);
    }

    public async Task<Series?> GetSeries(string externalId, MetadataBag metadata, CancellationToken cancellationToken)
    {
        ISeriesDetails? series;

        var settings = await unitOfWork.MetadataProviderSettingsRepository.GetMetadataProviderSettings(MetadataProvider.Hardcover, cancellationToken);
        var (bookFilter, editionFilter) = EditionFilters(settings.GetKey(HardcoverMetadataConfiguration.EditionLanguages).ToList());

        if (int.TryParse(externalId, out var seriesId))
        {
            var response = await hardcoverClient.GetSeriesById.ExecuteAsync(seriesId, bookFilter, editionFilter, cancellationToken);
            response.EnsureNoErrors();

            series = response.Data?.Series;
        }
        else
        {
            var response = await hardcoverClient.GetSeriesBySlug.ExecuteAsync(externalId, bookFilter, editionFilter, cancellationToken);
            response.EnsureNoErrors();

            series = response.Data?.Series.FirstOrDefault();
        }

        if (series == null) return null;

        var monitoredSeriesById = (await unitOfWork.MonitoredSeriesRepository
                .GetByHardcoverIds([series.Id.ToString()], cancellationToken))
            .GroupBy(s => s.HardcoverId)
            .ToDictionary(s => s.Key, s => s.Select(m => m.Id).ToList());

        return ConvertFromHardcoverSeries(settings, series, monitoredSeriesById);
    }

    private async Task<PagedList<MetadataSearchResult>> SearchBooks(MetadataSearchDto search, PaginationParams paginationParams,
        CancellationToken cancellationToken)
    {
        var page = paginationParams.PageNumber + 1;
        var perPage = paginationParams.PageSize;

        var searchResponse = await hardcoverClient.SearchBooks.ExecuteAsync(search.Query, page, perPage, cancellationToken);
        searchResponse.EnsureNoErrors();

        var searchData = searchResponse.Data?.Search;
        var bookIds = HitIds(searchData?.Results);
        if (bookIds.Count == 0)
        {
            return new PagedList<MetadataSearchResult>([], 0, (searchData?.Page ?? 1) - 1, perPage);
        }

        var settings = await unitOfWork.MetadataProviderSettingsRepository
            .GetMetadataProviderSettings(MetadataProvider.Hardcover, cancellationToken);
        var (_, editionFilter) = EditionFilters(settings.GetKey(HardcoverMetadataConfiguration.EditionLanguages).ToList());

        var booksResponse = await hardcoverClient.GetBooksByIds.ExecuteAsync(bookIds, editionFilter, cancellationToken);
        booksResponse.EnsureNoErrors();

        var booksById = (booksResponse.Data?.Books ?? []).ToDictionary(b => b.Id);

        var results = bookIds
            .Select(booksById.GetValueOrDefault)
            .Where(b => b is { CanonicalId: null, Compilation: false })
            .Select(b => ConvertFromHardcoverBook(settings, b!))
            .WhereNotNull()
            .ToList();

        return new PagedList<MetadataSearchResult>(results, results.Count, (searchData?.Page ?? 1) - 1, perPage);
    }

    public async Task<Series?> GetBook(string externalId, MetadataBag metadata, CancellationToken cancellationToken)
    {
        if (!int.TryParse(externalId, out var bookId)) return null;

        var settings = await unitOfWork.MetadataProviderSettingsRepository.GetMetadataProviderSettings(MetadataProvider.Hardcover, cancellationToken);
        var (_, editionFilter) = EditionFilters(settings.GetKey(HardcoverMetadataConfiguration.EditionLanguages).ToList());

        var response = await hardcoverClient.GetBookById.ExecuteAsync(bookId, editionFilter, cancellationToken);
        response.EnsureNoErrors();

        var book = response.Data?.Book;
        return book == null ? null : ConvertFromHardcoverBook(settings, book);
    }

    private static List<int> HitIds(System.Text.Json.JsonElement? results)
    {
        if (results is not { } json || !json.TryGetProperty("hits", out var hits)) return [];

        return hits.EnumerateArray()
            .Select(h => int.TryParse(h.GetProperty("document").GetProperty("id").GetString(), out var result) ? result : 0)
            .Where(i => i > 0)
            .ToList();
    }

    private static MetadataSearchResult? ConvertFromHardcoverBook(MetadataProviderSettings settings, IBookDetails book)
    {
        var allowedLanguages = settings.GetKey(HardcoverMetadataConfiguration.EditionLanguages).ToList();

        var edition = PreferredEdition(book, allowedLanguages);
        if (edition is null) return null;

        var title = CleanTitle(edition.Title ?? book.Title ?? string.Empty);

        var chapter = ToChapter(book, edition, title, null);

        var series = book.BookSeries.FirstOrDefault(bs => bs.Series != null);

        return new MetadataSearchResult
        {
            Id = book.Id.ToString(),
            Kind = MetadataKind.Book,
            Title = title,
            Summary = book.Description ?? string.Empty,
            Status = PublicationStatus.Completed,
            Year = book.ReleaseYear,
            Tags = chapter.Tags,
            People = chapter.People,
            KnownVolumes = 1,
            CoverUrl = book.Image?.Url,
            RefUrl = chapter.RefUrl,
            Links = chapter.RefUrl == null ? [] : [chapter.RefUrl],
            Chapters = [chapter],
            ContentFormat = ContentFormatOf(title, [book]),
            PartOfSeries = series == null
                ? null
                : new SeriesReference(series.Series!.Id.ToString(), CleanTitle(series.Series.Name), series.Position),
        };
    }

    private static BookEdition? PreferredEdition(IBookInfo book, IReadOnlyList<string> allowedLanguages)
    {
        return book.Editions
            .OrderBy(e => LanguageRank(e.Language?.Language, e.Language?.Code, allowedLanguages))
            .FirstOrDefault();
    }

    private static Chapter ToChapter(IBookInfo book, BookEdition edition, string title, float? position)
    {
        return new Chapter
        {
            Id = book.Id.ToString(),
            Title = title,
            Summary = book.Description ?? string.Empty,
            CoverUrl = book.Image?.Url,
            RefUrl = $"{HardcoverBaseUrl}/id/book/{book.Id}",
            Isbn = edition.Isbn,
            VolumeMarker = FormatVolumeMarker(position),
            ChapterMarker = string.Empty,
            SortOrder = position,
            ReleaseDate = edition.ReleaseDate?.ToUniversalTime() ?? book.ReleaseDate?.ToUniversalTime(),
            Tags = book.Taggings
                .Select(t => t.Tag)
                .Where(t => t.TagCategory.Category == "Genre")
                .Select(t => new Tag
                {
                    Id = t.Id.ToString(),
                    Value = t.Tag,
                    IsMarkedAsGenre = t.TagCategory.Category == "Genre",
                    MetadataProvider = MetadataProvider.Hardcover,
                }).ToList(),
            People = edition.Contributions
                .Where(c => c.Role != null)
                .Select(c => new Person
                {
                    Name = c.Author!.Name,
                    Roles = [c.Role!.Value]
                }).ToList(),
            TranslationGroups = []
        };
    }

    public Task<List<Cover>> GetCovers(string externalId, CancellationToken cancellationToken)
    {
        return Task.FromResult<List<Cover>>([]);
    }

    private static MetadataSearchResult ConvertFromHardcoverSeries(MetadataProviderSettings settings, ISeriesDetails series,
        Dictionary<string, List<Guid>> monitoredSeriesIds)
    {
        var allowedLanguages = settings.GetKey(HardcoverMetadataConfiguration.EditionLanguages).ToList();

        var realBooks = series.BookSeries.GroupBy(b => b.Position)
            .SelectMany<IGrouping<float?, IBookSeriesInfo>, IBookSeriesInfo>(g =>
            {
                if (g.Key == null)
                    return []; // Ignore books without a position

                var mostPopularBooks = g.MaxBy(b => b.Book!.UsersReadCount);

                return mostPopularBooks == null ? [] : [mostPopularBooks];
            })
            .ToList();

        var chapters = realBooks.Select(b =>
        {
            var book = b.Book!;

            var edition = PreferredEdition(book, allowedLanguages);
            if (edition is null) return null;

            var title = ParseChapterTitle(settings, edition.Title ?? book.Title ?? string.Empty, b.Position ?? 0);
            return ToChapter(book, edition, title, b.Position);
        }).WhereNotNull().ToList();

        return new MetadataSearchResult
        {
            Id = series.Id.ToString(),
            MonitoredSeriesId = monitoredSeriesIds.GetValueOrDefault(series.Id.ToString()) ?? [],
            Title = CleanTitle(series.Name),
            Summary = series.Description ?? string.Empty,
            Status = series.IsCompleted ?? false ? PublicationStatus.Completed : PublicationStatus.Unknown,
            Tags = [],
            People = SeriesPeople(series, chapters),
            HighestVolumeNumber = series.IsCompleted ?? false ? series.BooksCount : null,
            KnownVolumes = chapters.Count > 0 ? chapters.Count : series.BooksCount,
            CoverUrl = series.BookSeries.FirstOrDefault(b => b.Book?.Image != null)?.Book?.Image?.Url,
            RefUrl = $"{HardcoverBaseUrl}/id/series/{series.Id}",
            Links = [$"{HardcoverBaseUrl}/id/series/{series.Id}"],
            Chapters = chapters,
            ContentFormat = ContentFormatOf(series.Name, realBooks.Select(b => b.Book).OfType<IBookInfo>().ToList()),
        };
    }

    /// <summary>
    /// People across all books, with the series author first so it is always present
    /// </summary>
    private static List<Person> SeriesPeople(ISeriesDetails series, List<Chapter> chapters)
    {
        var people = chapters.SelectMany(c => c.People);
        if (!string.IsNullOrWhiteSpace(series.Author?.Name))
        {
            people = people.Prepend(Person.Create(series.Author.Name, PersonRole.Writer));
        }

        return people.DistinctBy(p => p.Name).ToList();
    }

    private static (books_bool_exp BookFilter, editions_bool_exp EditionFilter) EditionFilters(IReadOnlyList<string> languages)
    {
        if (languages.Count == 0)
            return (new books_bool_exp(), new editions_bool_exp());

        var editionFilter = new editions_bool_exp
        {
            Language = new languages_bool_exp
            {
                _or =
                [
                    new languages_bool_exp { Language = new String_comparison_exp { _in = languages.ToList() } },
                    new languages_bool_exp { Code2 = new String_comparison_exp { _in = languages.ToList() } },
                ]
            }
        };

        return (new books_bool_exp { Editions = editionFilter }, editionFilter);
    }

    private static int LanguageRank(string? name, string? code, IReadOnlyList<string> languages)
    {
        for (var i = 0; i < languages.Count; i++)
        {
            if (string.Equals(languages[i], name, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(languages[i], code, StringComparison.OrdinalIgnoreCase))
                return i;
        }

        return languages.Count;
    }

    internal static ContentFormat ContentFormatOf(string seriesName, IReadOnlyCollection<IBookInfo> books)
    {
        var titles = books.Select(b => b.Title ?? string.Empty).Prepend(seriesName).ToList();

        if (titles.Any(t => t.Contains("Manga", StringComparison.OrdinalIgnoreCase)))
            return ContentFormat.Manga;

        if (titles.Any(t => t.Contains("Light Novel", StringComparison.OrdinalIgnoreCase)))
            return ContentFormat.LightNovel;

        var category = books
            .GroupBy(b => b.Book_category_id)
            .OrderByDescending(g => g.Count())
            .Select(g => g.Key)
            .FirstOrDefault();

        /*
         * 1=Book,
         * 2=Novella,
         * 3=Short Story,
         * 4=Graphic Novel,
         * 5=Fan Fiction,
         * 6=Research Paper,
         * 7=Poetry,
         * 8=Collection,
         * 9=Web Novel,
         * 10=Light Novel
         */
        return category switch
        {
            4 => ContentFormat.Comic,
            9 or 10 => ContentFormat.LightNovel,
            _ => ContentFormat.Book, // Default to epub
        };
    }

    private static string CleanTitle(string title)
    {
        return title
            .Replace("(Manga)", string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace("(Light Novel)", string.Empty, StringComparison.OrdinalIgnoreCase)
            .Trim();
    }

    internal static string FormatVolumeMarker(float? position) =>
        position?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;

    public static string ParseChapterTitle(MetadataProviderSettings settings, string title, float? position)
    {
        if (position == null) return string.Empty;

        var chapterTitle = CleanTitle(title);
        var subtitle = string.Empty;

        var volumePositionMarker = $"Vol. {FormatVolumeMarker(position)}";
        var volumePositionMarkerIndex =
            chapterTitle.IndexOf(volumePositionMarker, StringComparison.InvariantCultureIgnoreCase);

        if (volumePositionMarkerIndex > -1)
        {
            var subtitleStartIndex = volumePositionMarkerIndex + volumePositionMarker.Length;
            subtitle = chapterTitle[subtitleStartIndex..].Trim(':', ' ');
        }

        if (settings.GetKey(HardcoverMetadataConfiguration.OnlyUseSubtitleAsChapterTitle))
        {
            return subtitle;
        }

        return string.IsNullOrEmpty(subtitle) ? chapterTitle : subtitle;
    }
}
