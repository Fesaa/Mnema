using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Serialization;
using Fizzler.Systems.HtmlAgilityPack;
using Flurl;
using HtmlAgilityPack;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using Mnema.API.Content.Parsing;
using Mnema.API.Content.Providers;
using Mnema.API.Data;
using Mnema.Common;
using Mnema.Common.Exceptions;
using Mnema.Common.Extensions;
using Mnema.Models.DTOs.Content;
using Mnema.Models.DTOs.UI;
using Mnema.Models.Entities.Content;
using Mnema.Models.Enums;
using Mnema.Models.GenericForms;
using Mnema.Models.Internal;
using Mnema.Models.Publication;
using Mnema.Providers.Extensions;

namespace Mnema.Providers.Webtoon;

internal partial class WebtoonRepository(
    ILogger<WebtoonRepository> logger,
    IDistributedCache cache,
    IHttpClientFactory httpClientFactory,
    IUnitOfWork unitOfWork,
    IParserService parserService)
    : IRepository
{
    private const string format = "dddd, dd MMM yyyy HH:mm:ss 'GMT'";
    private static readonly XmlSerializer XmlSerializer = new(typeof(RssFeed));

    private static readonly IMetadataKey<string> SearchType = MetadataKeys.String("search_type", "originals");
    private static readonly IMetadataKey<bool> ForceIndexChapterNumbers = MetadataKeys.Bool("forceIndexChapterNumbers");

    private HttpClient Client => httpClientFactory.CreateClient(nameof(Provider.Webtoons));

    public async Task<PagedList<SearchResult>> Search(SearchRequest request, PaginationParams pagination,
        CancellationToken cancellationToken)
    {
        var url = ("en/search/" + request.GetKey(SearchType))
            .SetQueryParam("keyword", request.Query)
            .SetQueryParam("page", pagination.PageNumber + 1); // Webtoons is 1 indexed

        var result = await Client.GetCachedStringAsync(url, cache, cancellationToken: cancellationToken);

        if (result.IsErr)
            throw new MnemaException(result.Error, "errors.providers.search-failed", result.Error?.Message);

        var baseUrl = Client.BaseAddress!.ToString();
        var document = result.Unwrap().ToHtmlDocument();

        var items = document.DocumentNode.QuerySelectorAll(".webtoon_list li a")
            .Select(node => new SearchResult
            {
                Id = node.GetAttributeValue("href", string.Empty).RemovePrefix(baseUrl),
                Name = node.QuerySelector(".title").InnerText,
                Provider = Provider.Webtoons,
                ImageUrl = ParseImageUrl(node.QuerySelector("img"), "src") ?? string.Empty,
                Url = node.GetAttributeValue("href", string.Empty),
                Tags =
                [
                    node.QuerySelector(".view_count").InnerText,
                    ..node.QuerySelector(".author")?.InnerText
                          .Split('/', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                      ?? []
                ]
            });

        var paginator = document.DocumentNode.QuerySelector("._pagination");
        var last = paginator?.QuerySelectorAll(".pagination").LastOrDefault()?.FirstChild?.InnerText.AsInt();
        if (paginator == null || last == null)
        {
            var list = items.ToList();
            return new PagedList<SearchResult>(list, list.Count, 0, list.Count);
        }

        var current = paginator.QuerySelector("[aria-current=\"true\"]")?.InnerText.AsInt();

        return new PagedList<SearchResult>(items, 30 * last.Value, current - 1 ?? 0, 30);
    }

    public async Task<Series> SeriesInfo(DownloadRequestDto request, CancellationToken cancellationToken)
    {
        var allowPartialChapterData = request.GetKey(RequestConstants.AllowPartialChapterData)
            && !request.GetKey(ForceIndexChapterNumbers);
        var baseUrl = Client.BaseAddress!.ToString().TrimEnd('/');

        List<string> pagesToVisit = [$"/{request.Id}"];
        HashSet<string> visitedPages = [];
        List<Chapter> chapters = [];

        HtmlNode? infoHeaderNode = null;
        HtmlNode? detailNode = null;
        string? coverUrl = null;
        string? backgroundUrl = null;
        string? backgroundOverlayUrl = null;

        for (var index = 0; index < pagesToVisit.Count; index++)
        {
            var currentPageSuffix = pagesToVisit[index];

            if (!visitedPages.Add(currentPageSuffix))
                continue;

            var pageUrl = baseUrl + currentPageSuffix;
            logger.LogTrace("Fetching page {pageUrl}", currentPageSuffix);

            var result = await Client.GetCachedStringAsync(pageUrl, cache, cancellationToken: cancellationToken);
            if (result.IsErr)
                throw new MnemaException(result.Error, "errors.providers.series-page-failed", request.Id, pageUrl, result.Error?.Message);

            var document = result.Unwrap().ToHtmlDocument();

            infoHeaderNode ??= document.DocumentNode.QuerySelector(".detail_header .info");
            detailNode ??= document.DocumentNode.QuerySelector(".detail");
            coverUrl ??= ParseImageUrl(document.DocumentNode.QuerySelector("meta[property='og:image']"), "content");

            if (backgroundUrl == null)
                (backgroundUrl, backgroundOverlayUrl) = ParseBackground(document);

            chapters.AddRange(ParseChapters(document));

            if (allowPartialChapterData)
                break;

            var discoveredPages = ParsePages(document.DocumentNode);
            foreach (var p in discoveredPages)
            {
                if (!visitedPages.Contains(p) && !pagesToVisit.Contains(p))
                {
                    pagesToVisit.Add(p);
                }
            }

            await Task.Delay(TimeSpan.FromMilliseconds(250), cancellationToken);
        }

        if (infoHeaderNode == null || detailNode == null)
            throw new MnemaException("errors.providers.series-parse-failed", request.Id);

        var noChapterMarkers = chapters.All(c => string.IsNullOrEmpty(c.ChapterMarker));

        return new Series
        {
            Id = request.Id,
            RefUrl = $"{baseUrl}/{request.Id}",
            Title = infoHeaderNode.QuerySelector(".subj")?.InnerText.Trim('\n', '\t') ?? "Unknown",
            Summary = detailNode.QuerySelector(".summary")?.InnerText ?? string.Empty,
            CoverUrl = coverUrl,
            BackgroundUrl = backgroundUrl,
            BackgroundOverlayUrl = backgroundOverlayUrl,
            Status = detailNode.QuerySelector(".day_info")?.InnerText.Contains("COMPLETED") ?? false
                ? PublicationStatus.Completed
                : PublicationStatus.Unknown,
            Tags = infoHeaderNode.QuerySelectorAll(".genre")?
                .Select(node => new Tag(node.InnerText, true))
                .ToList() ?? [],
            People = infoHeaderNode.QuerySelectorAll(".author_area a.author")?
                .Select(node => new Person
                {
                    Name = node.InnerText.Trim(),
                    Roles = [PersonRole.Writer]
                })
                .ToList() ?? [],
            Links = [],
            Chapters = chapters.Select((chapter, idx) =>
            {
                if (noChapterMarkers || request.Metadata.GetKey(ForceIndexChapterNumbers))
                {
                    chapter.ChapterMarker = (chapters.Count - idx).ToString();
                }

                return chapter with { SortOrder = idx };
            }).ToList()
        };

        List<string> ParsePages(HtmlNode rootNode)
        {
            return rootNode.QuerySelectorAll(".paginate a")
                .Select(node => node.GetAttributeValue("href", string.Empty))
                .Select(href => {
                    var clean = href.Split('#')[0];
                    clean = clean.Replace("&amp;", "&");

                    // 3. Normalize: Webtoon uses "?page=1" and no param interchangeably.
                    // If the URL ends in page=1, we strip it to match the initial ID-only URL.
                    if (clean.EndsWith("&page=1") || clean.EndsWith("?page=1"))
                        return clean.Replace("&page=1", "").Replace("?page=1", "");

                    return clean;
                })
                .Where(x => !string.IsNullOrWhiteSpace(x) && x != "/" && x != "#")
                .Distinct()
                .ToList();
        }
    }

    public async Task<IList<DownloadUrl>> ChapterUrls(MetadataBag metadata, Chapter chapter,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(chapter.RefUrl)) throw new MnemaException("errors.providers.chapter-url-missing");

        var result = await Client.GetCachedStringAsync(chapter.RefUrl, cache, cancellationToken: cancellationToken);
        if (result.IsErr) throw new MnemaException(result.Error, "errors.providers.chapter-urls-unknown");

        var document = result.Unwrap().ToHtmlDocument();

        return document.DocumentNode.QuerySelectorAll("#_imageList img")
            .Select(node => node.GetAttributeValue("data-url", string.Empty))
            .Where(s => !string.IsNullOrEmpty(s))
            .Select(s => new DownloadUrl(s, s))
            .ToList();
    }

    public async Task<IList<FeedRelease>> GetRecentlyUpdated(CancellationToken cancellationToken)
    {
        var toCheckIds = await unitOfWork.MonitoredSeriesRepository
            .GetScheduledExternalIds(Provider.Webtoons, cancellationToken);
        if (toCheckIds.Count == 0) return [];

        List<FeedRelease> releases = [];

        foreach (var id in toCheckIds)
        {
            var rssUrl = id.Replace("/canvas/", "/challenge/").Replace("/list?title_no=", "/rss?title_no=");

            var result = await Client.GetCachedStringAsync(rssUrl, cache, cancellationToken: cancellationToken);
            if (result.IsErr)
            {
                logger.LogWarning(result.Error, $"Failed to retrieve recently updated chapters for {id}");
                continue;
            }

            var feed = (RssFeed?) XmlSerializer.Deserialize(new StringReader(result.Unwrap()));
            if (feed == null)
            {
                logger.LogDebug("Failed to deserialize RSS feed for {id}", id);
                continue;
            }

            if (feed.Channel.Items.Count == 0) continue;

            // As we are observing rss feeds for the actual items, it is enough to append only the last one.
            // As if we haven't done downloaded this release (chapter), we will download any others as well
            var lastItem = feed.Channel.Items.First();
            releases.Add(new FeedRelease
            {
                ReleaseId = lastItem.Link,
                ReleaseName = lastItem.Title,
                Provider = Provider.Webtoons,
                ContentId = id,
                ContentName = feed.Channel.Title,
                ReleaseDate = DateTimeOffset.TryParseExact(lastItem.PubDate, format, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var offset)
                    ? offset.DateTime.ToUniversalTime()
                    : DateTime.UtcNow,
            });

            // Webtoons annoying rate limits, let us sleep a little bit.
            await Task.Delay(TimeSpan.FromMilliseconds(100), cancellationToken);
        }

        return releases;
    }

    public Task<List<FormFieldDefinition>> DownloadMetadata(CancellationToken cancellationToken)
    {
        return Task.FromResult<List<FormFieldDefinition>>([
            FormGenerator.Field(RequestConstants.IncludeCover),
            FormGenerator.Field(RequestConstants.TitleOverride, new FormFieldAttribute { Advanced = true }),
            FormGenerator.Field(ForceIndexChapterNumbers, new FormFieldAttribute { Advanced = true }),
        ]);
    }

    public Task<List<FormFieldDefinition>> Modifiers(CancellationToken cancellationToken)
    {
        return Task.FromResult<List<FormFieldDefinition>>([
            FormGenerator.Field(SearchType, new SelectFieldAttribute { DefaultValue = "Originals" }).WithOptions([
                SelectOption<string>.DefaultOption("originals", "Originals"),
                SelectOption<string>.Option("canvas", "Canvas"),
            ]),
        ]);
    }

    private List<Chapter> ParseChapters(HtmlDocument document)
    {
        return document.DocumentNode.QuerySelectorAll("._episodeItem").Select(listItem =>
        {
            var node = listItem.QuerySelector("a");

            var title = node.QuerySelector(".subj span").InnerText;
            var chapterMarker = node.QuerySelector(".tx")?.InnerText.RemovePrefix("#") ?? string.Empty;
            if (string.IsNullOrEmpty(chapterMarker))
            {
                chapterMarker = ParseChapterNumber(title);
            }

            if (string.IsNullOrEmpty(chapterMarker))
            {
                chapterMarker = node
                    .GetAttributeValue("data-episode-no", node.GetAttributeValue("href", string.Empty))
                    .Split('=')
                    .LastOrDefault()
                    ?.Trim();
            }

            return new Chapter
            {
                Id = node.GetAttributeValue("data-episode-no", node.GetAttributeValue("href", string.Empty)),
                Title = title,
                RefUrl = node.GetAttributeValue("href", string.Empty),
                CoverUrl = ParseImageUrl(node.QuerySelector("span img"), "src"),
                VolumeMarker = string.Empty,
                ChapterMarker = chapterMarker ?? string.Empty,
                Tags = [],
                People = [],
                TranslationGroups = []
            };
        }).ToList();
    }

    private static (string? Background, string? Overlay) ParseBackground(HtmlDocument document)
    {
        var style = document.DocumentNode.QuerySelector(".detail_bg")?.GetAttributeValue("style", string.Empty);
        var match = CssUrl().Match(HtmlEntity.DeEntitize(style ?? string.Empty));
        if (!match.Success) return (null, null);

        return (match.Groups[1].Value, ParseImageUrl(document.DocumentNode.QuerySelector(".detail_header .thmb img"), "src"));
    }

    [GeneratedRegex("""url\(\s*['"]?([^'")?\s]+)""")]
    private static partial Regex CssUrl();

    private static string? ParseImageUrl(HtmlNode? node, string attribute)
    {
        var url = node?.GetAttributeValue(attribute, string.Empty).Split('?')[0];
        return string.IsNullOrEmpty(url) ? null : url;
    }

    private string ParseChapterNumber(string input)
    {
        if (float.TryParse(input, CultureInfo.InvariantCulture, out _))
        {
            return input;
        }

        // 16 - 2
        var hyphenated = HyphenatedDecimal().Replace(input.Trim(), ".");
        if (float.TryParse(hyphenated, CultureInfo.InvariantCulture, out _))
        {
            return hyphenated;
        }

        var parseResult = parserService.ParseChapter(input, ContentFormat.Manga);
        if (!parserService.IsDefaultChapter(parseResult))
        {
            return parseResult;
        }

        return string.Empty;
    }

    [GeneratedRegex(@"\s*-\s*")]
    private static partial Regex HyphenatedDecimal();
}
