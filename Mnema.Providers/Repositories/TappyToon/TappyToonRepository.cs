using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Flurl;
using Hangfire;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using Mnema.API.Content.Providers;
using Mnema.API.Data;
using Mnema.API.Monitoring;
using Mnema.API.Settings;
using Mnema.Common;
using Mnema.Common.Exceptions;
using Mnema.Common.Extensions;
using Mnema.Models.DTOs.Content;
using Mnema.Models.DTOs.UI;
using Mnema.Models.Entities.Content;
using Mnema.Models.Enums;
using Mnema.Models.Publication;

namespace Mnema.Providers.Repositories.TappyToon;

public class TappyToonRepository(
    ILogger<TappyToonRepository> logger,
    TappyToonSession tappyToonSession,
    TappyToonPurchaser purchaser,
    IHttpClientFactory httpClientFactory,
    IDistributedCache cache,
    IBackgroundJobClient backgroundJobClient,
    IUnitOfWork unitOfWork): IRepository, IChapterStore, IConfigurationProvider
{
    private const int ChapterPageSize = 40;
    private const string ChapterCacheVersion = "v2:";
    private const string ComicCacheVersion = "v2:";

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
        var locale = providerSettings.GetKey(RequestConstants.LanguageKey);

        var scheduledSeries = await unitOfWork.MonitoredSeriesRepository
            .GetScheduledSeries(Provider.TappyToon, cancellationToken);

        await ForgetDisabledPurchases(scheduledSeries, cancellationToken);

        List<FeedRelease> releases = [];

        foreach (var series in scheduledSeries.Where(s => !string.IsNullOrEmpty(s.ExternalId)))
        {
            List<TappyToonChapter> chapters;
            try
            {
                chapters = await LoadAllChapters(series.ExternalId, locale, cancellationToken);
            }
            // Only failed requests, an expired login has to fail the entire check
            catch (MnemaException ex) when (ex.InnerException is HttpRequestException)
            {
                logger.LogWarning(ex, "Failed to load chapters for TappyToon series {SeriesId}", series.ExternalId);
                continue;
            }

            await PurchaseNewChapters(series, chapters, locale, cancellationToken);

            var lastUnlocked = ToChapters(chapters).MaxBy(chapter => chapter.SortOrder);
            if (lastUnlocked == null) continue;

            releases.Add(new FeedRelease
            {
                Provider = Provider.TappyToon,
                ReleaseId = lastUnlocked.Id,
                ReleaseName = lastUnlocked.Title,
                ContentId = series.ExternalId,
            });

            await Task.Delay(TimeSpan.FromMilliseconds(250), cancellationToken);
        }

        return releases;
    }

    private async Task ForgetDisabledPurchases(List<ScheduledSeries> scheduledSeries, CancellationToken cancellationToken)
    {
        try
        {
            var seriesIds = scheduledSeries
                .Where(s => s.Metadata.GetKey(TappyToonPurchaser.AutoPurchase))
                .Select(s => s.Id)
                .ToList();

            await unitOfWork.ChapterPurchaseRepository.DeleteOtherBaselines(Provider.TappyToon, seriesIds, cancellationToken);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(ex, "Failed to clean up the purchases of TappyToon series");
        }
    }

    private async Task PurchaseNewChapters(ScheduledSeries series, List<TappyToonChapter> chapters, string locale, CancellationToken cancellationToken)
    {
        if (!series.Metadata.GetKey(TappyToonPurchaser.AutoPurchase)) return;

        try
        {
            // The download starts right after this, and would still see the chapters as locked
            var result = await purchaser.PurchaseNewChapters(series, chapters, locale, cancellationToken);
            if (result.Attempted)
                await ClearCachedChapters(series.ExternalId, locale, chapters);

            if (result.NotBought)
                backgroundJobClient.Enqueue<IMonitoredSeriesService>(s => s.RefreshMetadata(series.Id, CancellationToken.None));
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(ex, "Failed to buy new chapters for TappyToon series {SeriesId}", series.ExternalId);
        }
    }

    public async Task<ChapterPurchase> BuyChapter(ScheduledSeries series, string chapterId, int price, CancellationToken cancellationToken)
    {
        var providerSettings = await unitOfWork.ProviderSettingsRepository.GetSettingsForProvider(Provider.TappyToon, cancellationToken);
        var locale = providerSettings.GetKey(RequestConstants.LanguageKey);

        var chapters = await LoadAllChapters(series.ExternalId, locale, cancellationToken);
        var chapter = chapters.FirstOrDefault(c => c.Id.ToString() == chapterId);
        if (chapter is not { IsAccessible: true })
            throw new BadRequestException("This chapter isn't available on TappyToon");

        var purchase = await purchaser.PurchaseChapter(series, chapter, price, locale, cancellationToken);
        await ClearCachedChapters(series.ExternalId, locale, chapters);

        return purchase;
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
            new SwitchFieldDefinition
            {
                Key = TappyToonPurchaser.AutoPurchase.Key,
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
            BackgroundUrl = comic.BackgroundUrl(),
            Status = comic.IsCompleted ? PublicationStatus.Completed : PublicationStatus.Ongoing,
            HighestChapterNumber = comic.TotalChaptersCount,
            Tags = genres.Select(g => new Tag(g, true))
                .Concat(comic.MajorLabels.WhereNot(genres.Contains).Select(t => new Tag(t)))
                .ToList(),
            People = [.. comic.Authors.Select(a => Person.Create(a.Name, PersonRole.Writer))],
            Links = [$"https://www.tappytoon.com/en/book/{comic.Slug}"],
            Chapters = ToChapters(await LoadAllChapters(comic.Id.ToString(), locale, cancellationToken),
                request.GetKey(RequestConstants.IncludeLockedChapters)),
        };
    }

    private async Task<TappyToonComic> LoadComic(string seriesId, string locale, CancellationToken cancellationToken)
    {
        var url = $"comics/{seriesId}"
            .SetQueryParam("excludes", "wait_until_free_next_id")
            .SetQueryParam("includes", "READING_DETAILS")
            .SetQueryParam("skipAgeRatingRestriction", "true")
            .SetQueryParam("locale", locale);

        var result = await HttpClient.GetCachedAsync<TappyToonComic>(url, cache, cancellationToken: cancellationToken, cacheKeyVersion: ComicCacheVersion);
        if (result.IsErr)
            throw new MnemaException($"Failed to get series info: {result.Error?.Message}", result.Error);

        return result.Unwrap();
    }

    private async Task<List<TappyToonChapter>> LoadAllChapters(string seriesId, string locale, CancellationToken cancellationToken)
    {
        List<TappyToonChapter> chapters = [];
        var cursor = 0;

        while (true)
        {
            var result = await HttpClient.GetCachedAsync<List<TappyToonChapter>>(ChaptersUrl(seriesId, locale, cursor), cache,
                cancellationToken: cancellationToken, cacheKeyVersion: ChapterCacheVersion);
            if (result.IsErr)
                throw new MnemaException($"Failed to get chapters: {result.Error?.Message}", result.Error);

            var page = result.Unwrap();
            chapters.AddRange(page);

            if (page.Count != ChapterPageSize)
            {
                return chapters;
            }

            cursor = page[^1].Order;
            await Task.Delay(TimeSpan.FromMilliseconds(250), cancellationToken);
        }
    }

    private async Task ClearCachedChapters(string seriesId, string locale, List<TappyToonChapter> chapters)
    {
        var cursors = chapters.Chunk(ChapterPageSize)
            .Where(page => page.Length == ChapterPageSize)
            .Select(page => page[^1].Order)
            .Prepend(0);

        foreach (var cursor in cursors)
        {
            await HttpClient.RemoveCachedAsync(ChaptersUrl(seriesId, locale, cursor), cache, CancellationToken.None, ChapterCacheVersion);
        }
    }

    private static string ChaptersUrl(string seriesId, string locale, int cursor)
    {
        var url = $"comics/{seriesId}/chapters"
            .SetQueryParam("limit", ChapterPageSize)
            .SetQueryParam("locale", locale);

        return cursor > 0
            ? url.SetQueryParam("cursor", $"sortKey={cursor},direction=ASC,skipAgeRatingRestriction=true".ToBase64())
            : url;
    }

    private static List<Chapter> ToChapters(List<TappyToonChapter> chapters, bool includeLocked = false)
    {
        return chapters
            .Where(tappyToonChapter => !tappyToonChapter.IsLocked || (includeLocked && tappyToonChapter.IsAccessible))
            .Select(tappyToonChapter => new Chapter
            {
                Id = tappyToonChapter.Id.ToString(),
                Title = tappyToonChapter.Title,
                Summary = string.Empty,
                VolumeMarker = string.Empty,
                ChapterMarker = (tappyToonChapter.Order + 1).ToString(),
                SortOrder = tappyToonChapter.Order + 1,
                ThumbnailUrl = tappyToonChapter.ProxiedThumbnailUrl(),
                IsLocked = tappyToonChapter.IsLocked,
                Price = tappyToonChapter.IsLocked ? tappyToonChapter.PointPrice : null,
            }).ToList();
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
            },
            new IntegerFieldDefinition
            {
                Key = TappyToonPurchaser.MaxPrice.Key,
                DefaultValue = 0,
                Validators = new FormValidatorsBuilder()
                    .WithRequired()
                    .WithPattern("[0-9]+")
                    .Build(),
            },
            new IntegerFieldDefinition
            {
                Key = TappyToonPurchaser.MaxPurchases.Key,
                DefaultValue = 1,
                Validators = new FormValidatorsBuilder()
                    .WithRequired()
                    .WithPattern("[0-9]+")
                    .Build(),
            }
        });
    }

    public async Task ReloadConfiguration(CancellationToken cancellationToken)
    {
        await tappyToonSession.RefreshAsync(cancellationToken);
    }
}
