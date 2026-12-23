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
    internal static string ToSearchQuery(string title)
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
            FormFieldDefinitions.EnumMetadataDropDown(RequestConstants.FormatKey, "pipes.format-pipe"),
            FormFieldDefinitions.EnumMetadataDropDown(RequestConstants.ContentFormatKey, "pipes.content-format-pipe"),
            new TextFieldDefinition
            {
                Key = RequestConstants.TitleOverride.Key,
            },
            new SwitchFieldDefinition
            {
                Key = RequestConstants.IncludeCover.Key,
                DefaultValue = false,
                Advanced = true,
            },
            new SwitchFieldDefinition
            {
                Key = RequestConstants.IgnoreNonMatchedVolumes.Key,
                DefaultValue = true,
                Advanced = true,
            },
            new SwitchFieldDefinition
            {
                Key = RequestConstants.AllowChapterDownloads.Key,
                Advanced = true,
            },
        ]);
    }

    public Task<List<FormFieldDefinition>> Modifiers(CancellationToken cancellationToken)
    {
        return Task.FromResult<List<FormFieldDefinition>>([
            new DropDownFieldDefinition<string>
            {
                Key = "category",
                Options = [
                    new SelectOption<string>("All", "0"),
                    new SelectOption<string>("Anime", "1_0"),
                    new SelectOption<string>("Anime - AMV", "1_1"),
                    new SelectOption<string>("Anime - English Translated", "1_2"),
                    new SelectOption<string>("Anime - Non English Translated", "1_3"),
                    new SelectOption<string>("Anime - Raw", "1_4"),
                    SelectOption<string>.DefaultOption("Literature", "3_0"),
                    new SelectOption<string>("Literature - English Translated", "3_1"),
                    new SelectOption<string>("Literature - Non English Translated", "3_2"),
                    new SelectOption<string>("Literature - Raw", "3_3"),
                ],
            },
            new DropDownFieldDefinition<string>
            {
                Key = "filter",
                Options = [
                    SelectOption<string>.DefaultOption("No Filter", "0"),
                    new SelectOption<string>("No Remakes", "1"),
                    new SelectOption<string>("Only Trusted", "2"),
                ],
            },
        ]);
    }
}
