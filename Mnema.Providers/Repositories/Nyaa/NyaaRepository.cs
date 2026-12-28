using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Serialization;
using Fizzler.Systems.HtmlAgilityPack;
using Flurl;
using HtmlAgilityPack;
using Microsoft.Extensions.Caching.Distributed;
using Mnema.API.Content.Parsing;
using Mnema.API.Content.Providers;
using Mnema.Common;
using Mnema.Common.Extensions;
using Mnema.Common.Helpers;
using Mnema.Models.DTOs.Content;
using Mnema.Models.DTOs.UI;
using Mnema.Models.Entities.Content;
using Mnema.Models.Enums;
using Mnema.Models.GenericForms;
using Mnema.Providers.Extensions;

namespace Mnema.Providers.Repositories.Nyaa;

public partial class NyaaRepository(
    IHttpClientFactory httpClientFactory, IGroupedReleaseDetector groupedReleaseDetector, IDistributedCache cache
    ): IContentRepository
{

    private static readonly XmlSerializer XmlSerializer = new(typeof(RssFeed));
    private const string BaseUrl = "https://nyaa.si";
    private const int PageSize = 75;
    private const string DateTimeFormat = "ddd, dd MMM yyyy HH:mm:ss '-0000'";
    private static readonly IMetadataKey<string> Category = MetadataKeys.String("category", "3_1");
    private static readonly IMetadataKey<string> Filter = MetadataKeys.String("filter", "0");

    private HttpClient HttpClient => httpClientFactory.CreateClient(nameof(Provider.Nyaa));

    public async Task<PagedList<SearchResult>> Search(SearchRequest request, PaginationParams pagination, CancellationToken cancellationToken)
    {
        var url = "/"
            .SetQueryParam("page", "rss")
            .SetQueryParam("c", request.GetKey(Category))
            .SetQueryParam("f", request.GetKey(Filter))
            .SetQueryParam("q", request.Query);

        var stream = await HttpClient.GetStreamAsync(url, cancellationToken);

        var feed = XmlHelper.Deserialize<RssFeed>(XmlSerializer, stream);
        if (feed == null)
        {
            return PagedList<SearchResult>.Empty();
        }

        var items = feed.Channel.Items.Select(item => new SearchResult
        {
            Id = item.InfoHash,
            Name = item.Title,
            Description = item.Description,
            Size = item.Size,
            ReleaseDate = item.PubDate.AsDateTime(DateTimeFormat),
            DownloadUrl = item.Link,
            Url = item.Guid.Value,
            Tags = [
                item.Category
            ],
            Provider = Provider.Nyaa
        }).ToList();

        return new PagedList<SearchResult>(items, items.Count, 1, items.Count);
    }

    public Task<IList<FeedRelease>> GetRecentlyUpdated(CancellationToken cancellationToken)
    {
        return GetReleases(string.Empty, cancellationToken);
    }

    public async Task<ReleasePage> SearchReleases(string title, int page, CancellationToken cancellationToken)
    {
        var query = ToSearchQuery(title);
        if (string.IsNullOrEmpty(query)) return new ReleasePage([], false);

        var (releases, hasMore) = page <= 1
            ? await GetFirstPage(query, cancellationToken)
            : await GetPage(query, page, cancellationToken);

        return new ReleasePage([.. releases.Where(r => r.Seeders > 0)], hasMore);
    }

    private async Task<ReleasePage> GetFirstPage(string query, CancellationToken cancellationToken)
    {
        var releases = await GetReleases(query, cancellationToken);

        return new ReleasePage([.. releases], releases.Count >= PageSize);
    }

    // The RSS feed always returns the first page
    private async Task<ReleasePage> GetPage(string query, int page, CancellationToken cancellationToken)
    {
        var url = "/"
            .SetQueryParam("c", "3_1")
            .SetQueryParam("f", "0")
            .SetQueryParam("q", query)
            .SetQueryParam("p", page);

        var document = new HtmlDocument();
        document.LoadHtml(await GetCached(url, cancellationToken));

        var releases = document.DocumentNode
            .QuerySelectorAll("table.torrent-list tbody tr")
            .Select(ParseRow)
            .WhereNotNull()
            .ToList();

        return new ReleasePage(releases, document.DocumentNode.QuerySelector("ul.pagination li.next a[href]") != null);
    }

    private async Task<string> GetCached(string url, CancellationToken cancellationToken)
    {
        var result = await HttpClient.GetCachedStringAsync(url, cache, cancellationToken: cancellationToken);
        if (result.Error != null) throw result.Error;

        return result.Unwrap();
    }

    private FeedRelease? ParseRow(HtmlNode row)
    {
        var view = row.QuerySelectorAll("a[href^='/view/']").FirstOrDefault(a => !a.HasClass("comments"));
        var download = row.QuerySelector("a[href^='/download/']")?.GetAttributeValue("href", null);
        var hash = InfoHashRegex().Match(row.QuerySelector("a[href^='magnet:']")?.GetAttributeValue("href", string.Empty) ?? string.Empty);
        var cells = row.QuerySelectorAll("td.text-center").ToList();

        // Links, size, date, seeders, leechers, downloads
        if (view == null || download == null || !hash.Success || cells.Count < 4) return null;

        var title = HtmlEntity.DeEntitize(view.GetAttributeValue("title", view.InnerText)).Trim();

        return new FeedRelease
        {
            ReleaseId = hash.Groups[1].Value.ToLowerInvariant(),
            ReleaseName = title,
            ReleaseDate = DateTimeOffset.FromUnixTimeSeconds(cells[2].GetAttributeValue("data-timestamp", 0L)).UtcDateTime,
            DownloadUrl = BaseUrl + download,
            Provider = Provider.Nyaa,
            IsGroupedRelease = groupedReleaseDetector.IsGroupedRelease(Provider.Nyaa, title),
            Seeders = int.TryParse(cells[3].InnerText.Trim(), out var seeders) ? seeders : 0,
            Size = cells[1].InnerText.Trim(),
            Url = BaseUrl + view.GetAttributeValue("href", string.Empty),
        };
    }

    [GeneratedRegex("btih:([0-9a-z]+)", RegexOptions.IgnoreCase)]
    private static partial Regex InfoHashRegex();

    /// <summary>
    /// Removes everything Nyaa uses as an operator, I.e. a word starting with - is excluded from the results
    /// </summary>
    private static string ToSearchQuery(string title)
    {
        return WhitespaceRegex().Replace(SearchOperatorRegex().Replace(title, " "), " ").Trim();
    }

    [GeneratedRegex(@"[""|()]|(?<![^\s""|()])-+")]
    private static partial Regex SearchOperatorRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();

    private async Task<IList<FeedRelease>> GetReleases(string query, CancellationToken cancellationToken)
    {
        var url = "/"
            .SetQueryParam("page", "rss")
            .SetQueryParam("c", "3_1")
            .SetQueryParam("f", "0");

        if (!string.IsNullOrEmpty(query))
            url = url.SetQueryParam("q", query);

        // Recently updated has to see the latest releases
        await using var stream = string.IsNullOrEmpty(query)
            ? await HttpClient.GetStreamAsync(url, cancellationToken)
            : new MemoryStream(Encoding.UTF8.GetBytes(await GetCached(url, cancellationToken)));

        var feed = XmlHelper.Deserialize<RssFeed>(XmlSerializer, stream);
        if (feed == null)
        {
            return [];
        }

        return feed.Channel.Items
            .Select(item => new FeedRelease
            {
                ReleaseId = item.InfoHash,
                ReleaseName = item.Title,
                ReleaseDate = item.PubDate.AsDateTime(DateTimeFormat) ?? DateTime.UtcNow,
                DownloadUrl = item.Link,
                Provider = Provider.Nyaa,
                IsGroupedRelease = groupedReleaseDetector.IsGroupedRelease(Provider.Nyaa, item.Title),
                Seeders = item.Seeders,
                Size = item.Size,
                Url = item.Guid.Value,
            })
            .ToList();
    }

    public Task<List<FormFieldDefinition>> DownloadMetadata(CancellationToken cancellationToken)
    {
        return Task.FromResult<List<FormFieldDefinition>>([
            FormGenerator.Field(RequestConstants.FormatKey, new SelectFieldAttribute("pipes.format-pipe")),
            FormGenerator.Field(RequestConstants.ContentFormatKey, new SelectFieldAttribute("pipes.content-format-pipe")),
            FormGenerator.Field(RequestConstants.TitleOverride),
            FormGenerator.Field(RequestConstants.IncludeCover, new FormFieldAttribute { Advanced = true, DefaultValue = false }),
            FormGenerator.Field(RequestConstants.IgnoreNonMatchedVolumes, new FormFieldAttribute { Advanced = true, DefaultValue = true }),
            FormGenerator.Field(RequestConstants.AllowChapterDownloads, new FormFieldAttribute { Advanced = true }),
        ]);
    }

    public Task<List<FormFieldDefinition>> Modifiers(CancellationToken cancellationToken)
    {
        return Task.FromResult<List<FormFieldDefinition>>([
            FormGenerator.Field(Category, new SelectFieldAttribute { DefaultValue = "3_0" }).WithOptions([
                SelectOption<string>.Option("All", "0"),
                SelectOption<string>.Option("Anime", "1_0"),
                SelectOption<string>.Option("Anime - AMV", "1_1"),
                SelectOption<string>.Option("Anime - English Translated", "1_2"),
                SelectOption<string>.Option("Anime - Non English Translated", "1_3"),
                SelectOption<string>.Option("Anime - Raw", "1_4"),
                SelectOption<string>.DefaultOption("Literature", "3_0"),
                SelectOption<string>.Option("Literature - English Translated", "3_1"),
                SelectOption<string>.Option("Literature - Non English Translated", "3_2"),
                SelectOption<string>.Option("Literature - Raw", "3_3"),
            ]),
            FormGenerator.Field(Filter, new SelectFieldAttribute()).WithOptions([
                SelectOption<string>.DefaultOption("No Filter", "0"),
                SelectOption<string>.Option("No Remakes", "1"),
                SelectOption<string>.Option("Only Trusted", "2"),
            ]),
        ]);
    }
}
