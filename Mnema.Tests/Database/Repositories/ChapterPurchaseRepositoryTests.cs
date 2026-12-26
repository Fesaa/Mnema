using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Mnema.Common;
using Mnema.Models.Entities.Content;
using Mnema.Models.Enums;
using Xunit.Abstractions;

namespace Mnema.Tests.Database.Repositories;

public class ChapterPurchaseRepositoryTests(ITestOutputHelper testOutputHelper) : DatabaseTests(testOutputHelper)
{
    private static readonly DateTime Now = new(2026, 12, 26, 20, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task GetPurchases_NewestFirst_WithoutBaselines()
    {
        var (unitOfWork, context, _) = await CreateDatabase();

        var series = CreateSeries("Let Loose");
        context.MonitoredSeries.Add(series);
        context.ChapterPurchases.AddRange(
            CreatePurchase(series, 29, ChapterPurchaseState.Baseline, Now.AddDays(1)),
            CreatePurchase(series, 1, ChapterPurchaseState.Bought, Now.AddDays(-1)),
            CreatePurchase(series, 2, ChapterPurchaseState.Bought, Now),
            CreatePurchase(series, 3, ChapterPurchaseState.NotBought, Now, "Not enough points"));
        await context.SaveChangesAsync();

        var purchases = await unitOfWork.ChapterPurchaseRepository.GetPurchases(null, null, PaginationParams.Default);

        Assert.Equal(3, purchases.TotalCount);
        Assert.Equal(["Episode 3", "Episode 2", "Episode 1"], purchases.Items.Select(p => p.Title));

        var newest = purchases.Items.First();
        Assert.Equal(series.Id, newest.MonitoredSeriesId);
        Assert.Equal("Let Loose", newest.SeriesTitle);
        Assert.Equal("1529", newest.ExternalId);
        Assert.Equal(400, newest.Price);
        Assert.Equal("Not enough points", newest.FailureReason);
    }

    [Fact]
    public async Task GetPurchases_FiltersOnStateAndQuery()
    {
        var (unitOfWork, context, _) = await CreateDatabase();

        var letLoose = CreateSeries("Let Loose");
        var other = CreateSeries("Lion's Heart");
        context.MonitoredSeries.AddRange(letLoose, other);
        context.ChapterPurchases.AddRange(
            CreatePurchase(letLoose, 1, ChapterPurchaseState.Bought, Now),
            CreatePurchase(letLoose, 2, ChapterPurchaseState.NotBought, Now),
            CreatePurchase(other, 3, ChapterPurchaseState.NotBought, Now));
        await context.SaveChangesAsync();

        var repository = unitOfWork.ChapterPurchaseRepository;

        var bySeries = await repository.GetPurchases("LET", ChapterPurchaseState.NotBought, PaginationParams.Default);
        Assert.Equal("Episode 2", Assert.Single(bySeries.Items).Title);

        var byChapter = await repository.GetPurchases("episode 3", null, PaginationParams.Default);
        Assert.Equal("Lion's Heart", Assert.Single(byChapter.Items).SeriesTitle);
    }

    [Fact]
    public async Task GetStateCounts_IgnoresBaselines()
    {
        var (unitOfWork, context, _) = await CreateDatabase();

        var series = CreateSeries("Let Loose");
        context.MonitoredSeries.Add(series);
        context.ChapterPurchases.AddRange(
            CreatePurchase(series, 4, ChapterPurchaseState.Baseline, Now),
            CreatePurchase(series, 1, ChapterPurchaseState.Bought, Now),
            CreatePurchase(series, 2, ChapterPurchaseState.Bought, Now),
            CreatePurchase(series, 3, ChapterPurchaseState.NotBought, Now));
        await context.SaveChangesAsync();

        var counts = (await unitOfWork.ChapterPurchaseRepository.GetStateCounts(null)).ToDictionary(c => c.State, c => c.Count);

        Assert.Equal(2, counts.Count);
        Assert.Equal(2, counts[ChapterPurchaseState.Bought]);
        Assert.Equal(1, counts[ChapterPurchaseState.NotBought]);
    }

    [Fact]
    public async Task DeletedSeries_KeepsPurchases_AndForgetsTheBaseline()
    {
        var (unitOfWork, context, _) = await CreateDatabase();

        var series = CreateSeries("Let Loose");
        var kept = CreateSeries("Lion's Heart");
        context.MonitoredSeries.AddRange(series, kept);
        context.ChapterPurchases.AddRange(
            CreatePurchase(series, 1, ChapterPurchaseState.Baseline, Now),
            CreatePurchase(series, 1, ChapterPurchaseState.Bought, Now),
            CreatePurchase(kept, 5, ChapterPurchaseState.Baseline, Now));
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();

        await context.MonitoredSeries.Where(s => s.Id == series.Id).ExecuteDeleteAsync();
        await unitOfWork.ChapterPurchaseRepository.DeleteOtherBaselines(Provider.TappyToon, [kept.Id]);

        var purchase = Assert.Single((await unitOfWork.ChapterPurchaseRepository.GetPurchases("loose", null, PaginationParams.Default)).Items);
        Assert.Null(purchase.MonitoredSeriesId);
        Assert.Equal("Let Loose", purchase.SeriesTitle);

        var baseline = Assert.Single(context.ChapterPurchases.Where(p => p.State == ChapterPurchaseState.Baseline));
        Assert.Equal(kept.Id, baseline.MonitoredSeriesId);
    }

    private static MonitoredSeries CreateSeries(string title) => new()
    {
        Id = Guid.NewGuid(),
        Title = title,
        Summary = string.Empty,
        BaseDir = "/base",
        Provider = Provider.TappyToon,
        ExternalId = "1529",
        HardcoverId = string.Empty,
        MangaBakaId = string.Empty,
        TitleOverride = string.Empty,
    };

    private static ChapterPurchase CreatePurchase(MonitoredSeries series, int order, ChapterPurchaseState state,
        DateTime createdUtc, string? failureReason = null) => new()
    {
        MonitoredSeriesId = series.Id,
        SeriesTitle = series.Title,
        Provider = series.Provider,
        ExternalId = series.ExternalId,
        ChapterId = order.ToString(),
        Title = $"Episode {order}",
        Language = "en",
        Order = order,
        Price = 400,
        State = state,
        FailureReason = failureReason,
        CreatedUtc = createdUtc,
    };
}
