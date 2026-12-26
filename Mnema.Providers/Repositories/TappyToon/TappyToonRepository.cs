using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Flurl;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using Mnema.API.Content.Providers;
using Mnema.API.Data;
using Mnema.API.Settings;
using Mnema.Common;
using Mnema.Common.Exceptions;
using Mnema.Common.Extensions;
using Mnema.Models.DTOs.Content;
using Mnema.Models.DTOs.UI;
using Mnema.Models.Enums;
using Mnema.Models.Publication;

namespace Mnema.Providers.Repositories.TappyToon;

public class TappyToonRepository(
    ILogger<TappyToonRepository> logger,
    TappyToonSession tappyToonSession,
    IHttpClientFactory httpClientFactory,
    IDistributedCache cache,
    IUnitOfWork unitOfWork): IRepository, IConfigurationProvider
{
    private HttpClient HttpClient => httpClientFactory.CreateClient(nameof(Provider.TappyToon));

    public async Task<PagedList<SearchResult>> Search(SearchRequest request, PaginationParams pagination, CancellationToken cancellationToken)
    {
        var providerSettings = await unitOfWork.ProviderSettingsRepository.GetSettingsForProvider(Provider.TappyToon, cancellationToken);

        var url = "comics"
            .SetQueryParam("keyword", request.Query)
            .SetQueryParam("excludes", "wait_until_free_next_id")
            .SetQueryParam("category", "comic")
            .SetQueryParam("searchOption", "default")
            .SetQueryParam("locale", providerSettings.GetKey(RequestConstants.LanguageKey));

        var result = await HttpClient.GetCachedAsync<List<TappyToonComic>>(url, cache, cancellationToken: cancellationToken);
        if (result.IsErr)
            throw new MnemaException($"Failed to search for series: {result.Error?.Message}", result.Error);

        var comics = result.Unwrap();
        var paginatedComics = comics
            .Skip(pagination.PageNumber * pagination.PageSize)
            .Take(pagination.PageSize)
            .Select(comic => new SearchResult
            {
                Id = comic.Id.ToString(),
                Name = comic.Title,
                Provider = Provider.TappyToon,
                Description = comic.LongDescription,
                Size = null,
                Tags = comic.Genres.Select(g => g.Name).ToList(),
                Url = $"https://www.tappytoon.com/en/book/{comic.Slug}",
                ImageUrl = comic.CoverUrl(),
            });

        return new PagedList<SearchResult>(paginatedComics, comics.Count, pagination.PageNumber, pagination.PageSize);

    }

    public async Task<IList<FeedRelease>> GetRecentlyUpdated(CancellationToken cancellationToken)
    {
        var providerSettings = await unitOfWork.ProviderSettingsRepository.GetSettingsForProvider(Provider.TappyToon, cancellationToken);
        var seriesIds = await unitOfWork.MonitoredSeriesRepository
            .GetScheduledExternalIds(Provider.TappyToon, cancellationToken);

        List<FeedRelease> releases = [];

        foreach (var seriesId in seriesIds.Where(id => !string.IsNullOrEmpty(id)))
        {
            List<Chapter> chapters;
            try
            {
                chapters = await LoadChapters(seriesId, providerSettings.GetKey(RequestConstants.LanguageKey), 0, cancellationToken);
            }
            // Only failed requests, an expired login has to fail the entire check
            catch (MnemaException ex) when (ex.InnerException is HttpRequestException)
            {
                logger.LogWarning(ex, "Failed to load chapters for TappyToon series {SeriesId}", seriesId);
                continue;
            }

            var lastUnlocked = chapters.MaxBy(chapter => chapter.SortOrder);
            if (lastUnlocked == null) continue;

            releases.Add(new FeedRelease
            {
                Provider = Provider.TappyToon,
                ReleaseId = lastUnlocked.Id,
                ReleaseName = lastUnlocked.Title,
                ContentId = seriesId,
            });

            await Task.Delay(TimeSpan.FromMilliseconds(250), cancellationToken);
        }

        return releases;
    }

    public Task<List<FormFieldDefinition>> DownloadMetadata(CancellationToken cancellationToken)
    {
        return Task.FromResult<List<FormFieldDefinition>>([
            new SwitchFieldDefinition
            {
                Key = RequestConstants.IncludeCover.Key,
                DefaultValue = true,
            },
            new TextFieldDefinition
            {
                Key = RequestConstants.TitleOverride.Key,
                Advanced = true,
            },
        ]);
    }

    public Task<List<FormFieldDefinition>> Modifiers(CancellationToken cancellationToken)
    {
        return Task.FromResult<List<FormFieldDefinition>>([]);
    }

    public async Task<Series> SeriesInfo(DownloadRequestDto request, CancellationToken cancellationToken)
    {
        var providerSettings = await unitOfWork.ProviderSettingsRepository.GetSettingsForProvider(Provider.TappyToon, cancellationToken);
        var locale = providerSettings.GetKey(RequestConstants.LanguageKey);

        var comic = await LoadComic(request.Id, locale, cancellationToken);

        var genres = comic.Genres.Select(g => g.Name).ToList();

        return new Series
        {
            Id = comic.Id.ToString(),
            Title = comic.Title,
            Summary = comic.LongDescription,
            CoverUrl = comic.CoverUrl(),
            NonProxiedCoverUrl = comic.CoverUrl(false),
            Status = comic.IsCompleted ? PublicationStatus.Completed : PublicationStatus.Ongoing,
            HighestChapterNumber = comic.TotalChaptersCount,
            Tags = genres.Select(g => new Tag(g, true))
                .Concat(comic.MajorLabels.WhereNot(genres.Contains).Select(t => new Tag(t)))
                .ToList(),
            People = [.. comic.Authors.Select(a => Person.Create(a.Name, PersonRole.Writer))],
            Links = [$"https://www.tappytoon.com/en/book/{comic.Slug}"],
            Chapters = await LoadChapters(comic.Id.ToString(), locale, 0, cancellationToken),
        };
    }

    private async Task<TappyToonComic> LoadComic(string seriesId, string locale, CancellationToken cancellationToken)
    {
        var url = $"comics/{seriesId}"
            .SetQueryParam("excludes", "wait_until_free_next_id")
            .SetQueryParam("includes", "READING_DETAILS")
            .SetQueryParam("skipAgeRatingRestriction", "true")
            .SetQueryParam("locale", locale);

        var result = await HttpClient.GetCachedAsync<TappyToonComic>(url, cache, cancellationToken: cancellationToken);
        if (result.IsErr)
            throw new MnemaException($"Failed to get series info: {result.Error?.Message}", result.Error);

        return result.Unwrap();
    }

    private async Task<List<Chapter>> LoadChapters(string seriesId, string locale, int offSet, CancellationToken cancellationToken)
    {
        const int limit = 40;

        var url = $"comics/{seriesId}/chapters"
            .SetQueryParam("limit", limit)
            .SetQueryParam("locale", locale);
        if (offSet > 0)
        {
            url = url.SetQueryParam("cursor", $"sortKey={offSet},direction=ASC,skipAgeRatingRestriction=true".ToBase64());
        }

        var result = await HttpClient.GetCachedAsync<List<TappyToonChapter>>(url, cache, cancellationToken: cancellationToken);
        if (result.IsErr)
            throw new MnemaException($"Failed to get chapters: {result.Error?.Message}", result.Error);

        var page = result.Unwrap();
        var chapters = page
            .Where(tappyToonChapter => tappyToonChapter.IsUserUnlocked || tappyToonChapter.IsFree)
            .Select(tappyToonChapter => new Chapter
            {
                Id = tappyToonChapter.Id.ToString(),
                Title = tappyToonChapter.Title,
                Summary = string.Empty,
                VolumeMarker = string.Empty,
                ChapterMarker = (tappyToonChapter.Order + 1).ToString(),
                SortOrder = tappyToonChapter.Order + 1,
            }).ToList();

        if (page.Count == limit)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(250), cancellationToken);
            chapters.AddRange(await LoadChapters(seriesId, locale, page[^1].Order, cancellationToken));
        }

        return chapters;
    }

    public async Task<IList<DownloadUrl>> ChapterUrls(MetadataBag metadata, Chapter chapter, CancellationToken cancellationToken)
    {
        var providerSettings = await unitOfWork.ProviderSettingsRepository.GetSettingsForProvider(Provider.TappyToon, cancellationToken);
        var locale = providerSettings.GetKey(RequestConstants.LanguageKey);

        var seriesId = metadata.GetKey(RequestConstants.ExternalIdKey);
        if (string.IsNullOrEmpty(seriesId))
            throw new MnemaException($"No series id found for chapter {chapter.Id}");

        // Is cached
        var comic = await LoadComic(seriesId, locale, cancellationToken);
        var variant = comic.IsSuperHighQualitySupported ? "super_high" : "high";

        var result = await LoadContents(chapter.Id, variant, locale, cancellationToken);
        if (result.IsErr)
            throw new MnemaException($"Failed to get chapter contents: {result.Error?.Message}", result.Error);

        return result.Unwrap().Media
            .OrderBy(media => media.SortKey)
            .Select(media => new DownloadUrl(media.Path, string.Empty))
            .ToList();
    }

    private Task<Result<TappyToonContents, HttpRequestException>> LoadContents(string chapterId, string variant, string locale, CancellationToken cancellationToken)
    {
        var url = "content-delivery/contents"
            .SetQueryParam("chapterId", chapterId)
            .SetQueryParam("variant", variant)
            .SetQueryParam("locale", locale);

        return HttpClient.GetJsonAsync<TappyToonContents>(url, HttpClientExtensions.JsonSerializerOptions, cancellationToken);
    }

    public Task<List<FormFieldDefinition>> GetFormControls(CancellationToken cancellationToken)
    {
        return Task.FromResult(new List<FormFieldDefinition>()
        {
            new TextFieldDefinition
            {
                Key = TappyToonSession.SessionCookie.Key
            },
            new DropDownFieldDefinition<string>
            {
                Key = RequestConstants.LanguageKey.Key,
                DefaultValue = "en",
                Options =
                [
                    SelectOption<string>.FromString("en"),
                    SelectOption<string>.FromString("fr"),
                    SelectOption<string>.FromString("de")
                ]
            }
        });
    }

    public async Task ReloadConfiguration(CancellationToken cancellationToken)
    {
        await tappyToonSession.RefreshAsync(cancellationToken);
    }
}
