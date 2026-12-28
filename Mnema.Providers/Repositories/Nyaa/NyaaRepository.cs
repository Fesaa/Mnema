using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Serialization;
using Flurl;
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
    IHttpClientFactory httpClientFactory, IGroupedReleaseDetector groupedReleaseDetector
    ): IContentRepository
{

    private static readonly XmlSerializer XmlSerializer = new(typeof(RssFeed));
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

    public async Task<IList<FeedRelease>> SearchReleases(string title, CancellationToken cancellationToken)
    {
        var query = ToSearchQuery(title);
        if (string.IsNullOrEmpty(query)) return [];

        var releases = await GetReleases(query, cancellationToken);

        return [.. releases.Where(r => r.Seeders > 0)];
    }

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

        var stream = await HttpClient.GetStreamAsync(url, cancellationToken);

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
