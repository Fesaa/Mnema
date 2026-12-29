using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Flurl;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Mnema.API.Connections;
using Mnema.API.Data;
using Mnema.Common;
using Mnema.Common.Extensions;
using Mnema.Models.DTOs.Content;
using Mnema.Models.Entities.Content;
using Mnema.Models.Enums;
using Mnema.Models.Internal;

namespace Mnema.Providers.Repositories.TappyToon;

public readonly record struct PurchaseResult(bool Attempted, bool NotBought);

public sealed class TappyToonPurchaser(
    ILogger<TappyToonPurchaser> logger,
    IServiceScopeFactory scopeFactory,
    IHttpClientFactory httpClientFactory,
    IConnectionService connectionService)
{
    public static readonly IMetadataKey<bool> AutoPurchase = MetadataKeys.Bool("auto_purchase");

    /// <summary>
    /// In points, 0 is no limit
    /// </summary>
    public static readonly IMetadataKey<int> MaxPrice = MetadataKeys.Int("autoPurchaseMaxPrice", 0);
    public static readonly IMetadataKey<int> MaxPurchases = MetadataKeys.Int("autoPurchaseMaxPurchases", 1);

    // Error codes
    private const int NotEnoughBalance = 9911;
    private const int PriceNotEqual = 9200;
    private const int AlreadyUnlocked = 9201;

    /// <summary>
    /// Buys the chapters released since the last check, and marks them as unlocked
    /// </summary>
    public async Task<PurchaseResult> PurchaseNewChapters(ScheduledSeries series, IReadOnlyList<TappyToonChapter> chapters, string locale,
        CancellationToken cancellationToken)
    {
        var released = chapters.Where(c => c.IsAccessible).ToList();
        var latest = released.MaxBy(c => c.Order);
        if (latest == null) return default;

        using var scope = scopeFactory.CreateScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        var settings = await unitOfWork.ProviderSettingsRepository.GetSettingsForProvider(Provider.TappyToon, cancellationToken);
        var baseline = await unitOfWork.ChapterPurchaseRepository.GetBaseline(series.Id, cancellationToken);

        // Starts over if the series was linked to something else, or the language changed
        int? lastOrder = baseline?.Provider == Provider.TappyToon && baseline.ExternalId == series.ExternalId && baseline.Language == locale
            ? baseline.Order
            : null;
        if (lastOrder >= latest.Order) return default;

        var locked = released
            .Where(c => c.Order > lastOrder && c.IsLocked)
            .OrderBy(c => c.Order)
            .Select(c => (Chapter: c, Purchase: ToPurchase(series, c, locale, ChapterPurchaseState.Pending)))
            .ToList();
        var purchases = locked.Select(l => l.Purchase).ToList();

        // Save before purchases to ensure no double purchases
        MoveBaseline(unitOfWork, baseline, ToPurchase(series, latest, locale, ChapterPurchaseState.Baseline));
        unitOfWork.ChapterPurchaseRepository.AddRange(purchases);
        await unitOfWork.CommitAsync(cancellationToken);

        if (locked.Count == 0) return default;

        var maxPrice = settings.GetKey(MaxPrice);
        var maxPurchases = settings.GetKey(MaxPurchases);
        var tooMany = locked.Count > maxPurchases
            ? $"{locked.Count} new chapters is more than your maximum of {maxPurchases}"
            : null;
        var attempted = false;

        foreach (var (chapter, purchase) in locked)
        {
            purchase.FailureReason = tooMany ?? ReasonNotToBuy(purchase.Price, maxPrice);
            if (purchase.FailureReason != null)
            {
                purchase.State = ChapterPurchaseState.NotBought;
                continue;
            }

            attempted = true;

            // Not cancellable, we have to know what happened to the points
            (purchase.State, purchase.FailureReason) = await Purchase(chapter, purchase.Price!.Value, locale);
            chapter.IsUserUnlocked = IsUnlocked(purchase);
        }

        Communicate(series, locked);
        await SaveOutcome(unitOfWork, series);

        return new PurchaseResult(attempted, purchases.Any(p => !IsUnlocked(p)));
    }

    /// <summary>
    /// Buys a chapter the user asked for, the limits only apply to automatic purchases
    /// </summary>
    public async Task<ChapterPurchase> PurchaseChapter(ScheduledSeries series, TappyToonChapter chapter, int price, string locale,
        CancellationToken cancellationToken)
    {
        if (!chapter.IsLocked) return ToPurchase(series, chapter, locale, ChapterPurchaseState.AlreadyUnlocked);

        using var scope = scopeFactory.CreateScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        var purchase = ToPurchase(series, chapter, locale, ChapterPurchaseState.Pending);
        purchase.Price = price;

        unitOfWork.ChapterPurchaseRepository.AddRange([purchase]);
        await unitOfWork.CommitAsync(cancellationToken);

        (purchase.State, purchase.FailureReason) = await Purchase(chapter, price, locale);
        logger.LogInformation("Purchase of {Chapter} of {Title} for {Price} points: {State} {Reason}",
            chapter.Title, series.Title, price, purchase.State, purchase.FailureReason);

        await SaveOutcome(unitOfWork, series);

        return purchase;
    }

    private async Task SaveOutcome(IUnitOfWork unitOfWork, ScheduledSeries series)
    {
        try
        {
            await unitOfWork.CommitAsync(CancellationToken.None);
        }
        catch (Exception ex)
        {
            // The points are spent, continue so the chapters are downloaded
            logger.LogError(ex, "Failed to save the purchases of {Title}", series.Title);
        }
    }

    private static void MoveBaseline(IUnitOfWork unitOfWork, ChapterPurchase? baseline, ChapterPurchase latest)
    {
        if (baseline == null)
        {
            unitOfWork.ChapterPurchaseRepository.AddRange([latest]);
            return;
        }

        baseline.Provider = latest.Provider;
        baseline.SeriesTitle = latest.SeriesTitle;
        baseline.ExternalId = latest.ExternalId;
        baseline.ChapterId = latest.ChapterId;
        baseline.Title = latest.Title;
        baseline.CoverUrl = latest.CoverUrl;
        baseline.Language = latest.Language;
        baseline.Order = latest.Order;
        baseline.Price = latest.Price;
    }

    private static bool IsUnlocked(ChapterPurchase purchase)
    {
        return purchase.State is ChapterPurchaseState.Bought or ChapterPurchaseState.AlreadyUnlocked;
    }

    private void Communicate(ScheduledSeries series, List<(TappyToonChapter Chapter, ChapterPurchase Purchase)> purchases)
    {
        var bought = purchases.Where(p => p.Purchase.State == ChapterPurchaseState.Bought).ToList();
        if (bought.Count > 0)
        {
            var info = ToInfo(series, bought);
            logger.LogInformation("Bought {Amount} chapters of {Title}: {Chapters}", bought.Count, series.Title, info.ToMessage());
            connectionService.CommunicateChaptersPurchased(info);
        }

        // Includes the ones with an unknown outcome, the reason says to check your account
        var notBought = purchases.Where(p => !IsUnlocked(p.Purchase)).ToList();
        if (notBought.Count > 0)
        {
            var info = ToInfo(series, notBought);
            logger.LogWarning("Did not buy {Amount} chapters of {Title}: {Chapters}", notBought.Count, series.Title, info.ToMessage());
            connectionService.CommunicateChaptersNotPurchased(info);
        }
    }

    private static string? ReasonNotToBuy(int? price, int maxPrice)
    {
        if (price == null) return "It has no price in points";

        return maxPrice > 0 && price > maxPrice ? $"Costs more than your maximum of {maxPrice} points" : null;
    }

    private async Task<(ChapterPurchaseState State, string? FailureReason)> Purchase(TappyToonChapter chapter, int price, string locale)
    {
        try
        {
            using var client = httpClientFactory.CreateClient(nameof(Provider.TappyToon));
            using var response = await client.PostAsJsonAsync( "unlocks".SetQueryParam("locale", locale).ToString(),
                new TappyToonUnlockRequest
                {
                    ComicId = chapter.ComicId,
                    ChapterIds = [chapter.Id],
                    Currency = TappyToonPrice.Point,
                    Amount = price,
                },
                HttpClientExtensions.JsonSerializerOptions,
                CancellationToken.None);

            var body = await response.Content.ReadAsStringAsync(CancellationToken.None);

            if (response.IsSuccessStatusCode)
            {
                var unlocked = JsonSerializer.Deserialize<TappyToonUnlockResponse>(body, HttpClientExtensions.JsonSerializerOptions);

                return unlocked?.ChapterIds?.Contains(chapter.Id) == true
                    ? (ChapterPurchaseState.Bought, null)
                    : (ChapterPurchaseState.Pending, "TappyToon did not confirm the purchase, check your account");
            }

            logger.LogWarning("TappyToon refused to unlock chapter {ChapterId} with status {Status}: {Body}",
                chapter.Id, (int)response.StatusCode, body);

            return ErrorCode(body) switch
            {
                AlreadyUnlocked => (ChapterPurchaseState.AlreadyUnlocked, null),
                NotEnoughBalance => (ChapterPurchaseState.NotBought, "Not enough points"),
                PriceNotEqual => (ChapterPurchaseState.NotBought, "The price has changed"),
                _ when (int)response.StatusCode >= 500 => (ChapterPurchaseState.Pending, "TappyToon did not confirm the purchase, check your account"),
                _ => (ChapterPurchaseState.NotBought, $"TappyToon refused the purchase ({(int)response.StatusCode})"),
            };
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to unlock TappyToon chapter {ChapterId}", chapter.Id);

            // The points may be spent
            return (ChapterPurchaseState.Pending, "Something went wrong during the purchase, check your account");
        }
    }

    private static int? ErrorCode(string body)
    {
        try
        {
            return JsonSerializer.Deserialize<TappyToonError>(body, HttpClientExtensions.JsonSerializerOptions)?.Code;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static ChapterPurchase ToPurchase(ScheduledSeries series, TappyToonChapter chapter, string locale, ChapterPurchaseState state) => new()
    {
        MonitoredSeriesId = series.Id,
        SeriesTitle = series.Title,
        Provider = Provider.TappyToon,
        ExternalId = series.ExternalId,
        ChapterId = chapter.Id.ToString(),
        Title = chapter.Title,
        CoverUrl = chapter.ThumbnailUrl,
        Language = locale,
        Order = chapter.Order,
        Price = chapter.PointPrice,
        State = state,
    };

    private static ChapterPurchaseInfo ToInfo(ScheduledSeries series, List<(TappyToonChapter Chapter, ChapterPurchase Purchase)> purchases) => new()
    {
        MonitoredSeriesId = series.Id,
        SeriesTitle = series.Title,
        Provider = Provider.TappyToon,
        Url = $"https://www.tappytoon.com/en/book/{series.ExternalId}",
        CoverUrl = ImageProxy.ToUpstream(series.CoverUrl),
        ChapterCoverUrl = purchases.Count == 1 ? purchases[0].Chapter.ThumbnailUrl : null,
        Chapters = purchases.Select(p => p.Purchase).ToList(),
    };
}
