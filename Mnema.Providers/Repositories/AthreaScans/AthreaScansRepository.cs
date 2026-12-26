using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Fizzler.Systems.HtmlAgilityPack;
using HtmlAgilityPack;
using Microsoft.Extensions.Caching.Distributed;
using Mnema.API.Content.Providers;
using Mnema.Common;
using Mnema.Common.Exceptions;
using Mnema.Common.Extensions;
using Mnema.Models.DTOs.Content;
using Mnema.Models.DTOs.UI;
using Mnema.Models.Entities.Content;
using Mnema.Models.Enums;
using Mnema.Models.Publication;
using Mnema.Providers.Extensions;

namespace Mnema.Providers.Repositories.AthreaScans;

public class AthreaScansRepository(IHttpClientFactory httpClientFactory, IDistributedCache cache): IRepository
{

    private HttpClient HttpClient => httpClientFactory.CreateClient(nameof(Provider.AthreaScans));

    public async Task<PagedList<SearchResult>> Search(SearchRequest request, PaginationParams pagination, CancellationToken cancellationToken)
    {
        var url = $"/page/{pagination.PageNumber}/?s={request.Query}";

        var result = await HttpClient.GetCachedStringAsync(url, cache, cancellationToken: cancellationToken);
        if (result.IsErr)
            throw new MnemaException($"Failed to load search results: {result.Error?.Message}", result.Error);

        var document = result.Unwrap().ToHtmlDocument();

        var results = document.DocumentNode.QuerySelectorAll(".listupd > div.bs") ?? [];
        var paginator = document.DocumentNode.QuerySelectorAll("a.page-numbers").ToList();

        var totalPages = paginator.Count > 1 ? paginator[^2].InnerText.AsInt() : 1;

        var items = results.Select(node =>
        {
            var id = GetIdFromAnchor(node.QuerySelector("a"));

            var title = node.QuerySelector("a")?.GetAttributeValue("title", string.Empty);

            if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(title)) return null;

            return new SearchResult
            {
                Id = id,
                Name = title,
                ImageUrl = node.QuerySelector("img")?.GetAttributeValue("src", string.Empty) ?? string.Empty,
                Url = node.QuerySelector("a")?.GetAttributeValue("href", string.Empty),
                Provider = Provider.AthreaScans
            };
        }).WhereNotNull().ToList();

        if (items.Count == 0)
        {
            return PagedList<SearchResult>.Empty();
        }

        return new PagedList<SearchResult>(items, totalPages * 10, pagination.PageNumber, 10);
    }

    public async Task<IList<FeedRelease>> GetRecentlyUpdated(CancellationToken cancellationToken)
    {
        var result = await HttpClient.GetCachedStringAsync("/", cache, cancellationToken: cancellationToken);
        if (result.IsErr)
            throw new MnemaException($"Failed to load recently updated: {result.Error?.Message}", result.Error);

        var document = result.Unwrap().ToHtmlDocument();

        var series = document.DocumentNode.QuerySelectorAll(".listupd > div.bs > div > div.bigor") ?? [];

        return series.Select(node =>
        {
            var seriesId = GetIdFromAnchor(node.QuerySelector("div.tt > a"));

            if (string.IsNullOrEmpty(seriesId)) return null;

            var title = node.QuerySelector("div.tt > a")?.InnerText;

            // We return the most recent chapter regardless of it being available, as this page shows
            // the latest chapters even if it's older that got released for free.
            // I don't know if paid ones ever get released while no free one is available, but if so,
            // they'll be started and cancelled right after for having no chapters to download.
            var lastAvailableChapter = node
                .QuerySelectorAll("li")
                .FirstOrDefault();

            if (lastAvailableChapter == null) return null;

            var chapterId = GetIdFromAnchor(lastAvailableChapter.QuerySelector("a"));

            if (string.IsNullOrEmpty(chapterId)) return null;

            return new FeedRelease
            {
                Provider = Provider.AthreaScans,
                ReleaseId = chapterId,
                ReleaseName = lastAvailableChapter.InnerText,
                ContentId = seriesId,
                ContentName = title ?? string.Empty,
                ReleaseDate = DateTime.UtcNow,
            };
        }).WhereNotNull().ToList();
    }

    public Task<List<FormFieldDefinition>> DownloadMetadata(CancellationToken cancellationToken)
    {
        return Task.FromResult<List<FormFieldDefinition>>([
            new SwitchFieldDefinition
            {
                Key = RequestConstants.IncludeCover.Key,
                DefaultValue = true
            },
            new TextFieldDefinition
            {
                Key = RequestConstants.TitleOverride.Key,
                Advanced = true
            },
        ]);
    }

    public Task<List<FormFieldDefinition>> Modifiers(CancellationToken cancellationToken)
    {
        return Task.FromResult<List<FormFieldDefinition>>([]);
    }

    public async Task<Series> SeriesInfo(DownloadRequestDto request, CancellationToken cancellationToken)
    {
        var url = "/manga/" + request.Id;

        var result = await HttpClient.GetCachedStringAsync(url, cache, cancellationToken: cancellationToken);
        if (result.IsErr)
            throw new MnemaException($"Failed to retrieve series info {request.Id}: {result.Error?.Message}", result.Error);

        var document = result.Unwrap().ToHtmlDocument();

        var chapterNodes = document.DocumentNode.QuerySelectorAll("li > div.chbox").ToList();

        var chapters = chapterNodes
            .Where(n => n.QuerySelector(".text-gold") == null)
            .Select(node => {
                var chapterId = GetIdFromAnchor(node.QuerySelector("a"));
                var chapterMarker = GetChapterMarker(node);
                if (string.IsNullOrEmpty(chapterId) || string.IsNullOrEmpty(chapterMarker)) return null;

                return new Chapter
                {
                    Id = chapterId,
                    Title = string.Empty,
                    VolumeMarker = string.Empty,
                    ChapterMarker = chapterMarker,
                    Tags = [],
                    People = [],
                    TranslationGroups = []
                };
            })
            .WhereNotNull()
            .Select(c => c with
            {
                SortOrder = c.ChapterNumber(),
            }).ToList();

        var infoTableRows = document.DocumentNode.QuerySelectorAll("table.infotable tr")
            .Select(node =>
            {
                var columns = node.QuerySelectorAll("td").ToList();
                var key = columns.ElementAtOrDefault(0)?.InnerText.ToLower();
                var value = columns.ElementAtOrDefault(1)?.InnerText;

                if (string.IsNullOrEmpty(key) || string.IsNullOrEmpty(value)) return null;

                return (KeyValuePair<string, string>?) new KeyValuePair<string, string>(key, value);
            })
            .WhereNotNull()
            .ToDictionary(kv => kv!.Value.Key, kv => kv!.Value.Value);

        var author = infoTableRows.TryGetValue("author", out var authorName) ? Person.Create(authorName, PersonRole.Writer) : null;
        var artist = infoTableRows.TryGetValue("artist", out var artistName) ? Person.Create(artistName, PersonRole.Colorist) : null;
        List<Person?> people = [author, artist];

        var status = ParseStatus(GetDetail(document.DocumentNode, ".asv-status"));

        var highestChapter = status == PublicationStatus.Completed
            ? chapterNodes.Max(n => ParseChapterNumber(GetChapterMarker(n)))
            : null;

        return new Series
        {
            Id = request.Id,
            Title = document.DocumentNode.QuerySelector(".entry-title")?.InnerText ?? string.Empty,
            Summary = document.DocumentNode.QuerySelector(".entry-content.entry-content-single")?.InnerText ?? string.Empty,
            LocalizedSeries = GetDetail(document.DocumentNode, ".asv-alternative") ?? infoTableRows.GetValueOrDefault("alternative", string.Empty),
            CoverUrl = document.DocumentNode.QuerySelector(".seriestucontl > div > img")?.GetAttributeValue("src", string.Empty),
            Status = status,
            HighestChapterNumber = highestChapter,
            Tags = document.DocumentNode.QuerySelectorAll("div.seriestugenre > a")
                .Select(node => new Tag(node.InnerText, true)).ToList(),
            People = people.WhereNotNull().ToList(),
            Links = [],
            Chapters = chapters
        };
    }

    public async Task<IList<DownloadUrl>> ChapterUrls(MetadataBag metadata, Chapter chapter,
        CancellationToken cancellationToken)
    {
        var result = await HttpClient.GetCachedStringAsync(chapter.Id, cache, cancellationToken: cancellationToken);
        if (result.IsErr)
            throw new MnemaException($"Failed to retrieve chapter urls for {chapter.Id}: {result.Error?.Message}", result.Error);

        var document = result.Unwrap().ToHtmlDocument();

        var reader = document.DocumentNode.SelectSingleNode("//div[@id='readerarea']");

        return reader.QuerySelectorAll("img")
            .Select(node => node.GetAttributeValue("src", string.Empty))
            .Where(url => !string.IsNullOrEmpty(url))
            .Select(s => new DownloadUrl(s, s, ".webp"))
            .ToList();
    }

    private static string? GetDetail(HtmlNode document, string selector)
    {
        var node = document.QuerySelector(selector);
        if (node == null) return null;

        var value = string.Concat(node.ChildNodes
            .Where(child => child.NodeType == HtmlNodeType.Text)
            .Select(child => child.InnerText)).Trim();

        return string.IsNullOrEmpty(value) ? null : value;
    }

    private static PublicationStatus ParseStatus(string? status)
    {
        return status?.ToLowerInvariant() switch
        {
            "ongoing" => PublicationStatus.Ongoing,
            "completed" => PublicationStatus.Completed,
            "hiatus" => PublicationStatus.Paused,
            "dropped" or "cancelled" or "canceled" => PublicationStatus.Cancelled,
            _ => PublicationStatus.Unknown
        };
    }

    private static float? ParseChapterNumber(string? marker)
    {
        return float.TryParse(marker, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : null;
    }

    private static string? GetChapterMarker(HtmlNode node)
    {
        return node.QuerySelector(".chapternum")?.InnerText?
            ["Chapter".Length..]
            .Trim();
    }

    private static string? GetIdFromAnchor(HtmlNode? node)
    {
        return node?
            .GetAttributeValue("href", string.Empty)
            .Trim('/').Split('/')
            .LastOrDefault();
    }
}
