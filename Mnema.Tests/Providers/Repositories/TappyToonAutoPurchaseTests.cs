using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using Hangfire;
using Hangfire.Common;
using JetBrains.Annotations;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Mnema.API.Connections;
using Mnema.API.Data;
using Mnema.API.Monitoring;
using Mnema.Common;
using Mnema.Common.Exceptions;
using Mnema.Database;
using Mnema.Models.DTOs.Content;
using Mnema.Models.Entities;
using Mnema.Models.Entities.Content;
using Mnema.Models.Enums;
using Mnema.Models.Publication;
using Mnema.Providers.Repositories.TappyToon;
using NSubstitute;
using Xunit.Abstractions;

namespace Mnema.Tests.Providers.Repositories;

[TestSubject(typeof(TappyToonPurchaser))]
public class TappyToonAutoPurchaseTests(ITestOutputHelper testOutputHelper) : DatabaseTests(testOutputHelper)
{
    private const int ComicId = 1669;

    private readonly FakeTappyToon _tappyToon = new();
    private readonly IBackgroundJobClient _backgroundJobClient = Substitute.For<IBackgroundJobClient>();
    private readonly List<ChapterPurchaseInfo> _bought = [];
    private readonly List<ChapterPurchaseInfo> _notBought = [];
    private SqliteMnemaDataContext _context = null!;
    private TappyToonRepository _repository = null!;

    [Fact]
    public async Task FirstCheck_DoesNotBuyTheBacklog()
    {
        await Setup();
        _tappyToon.AddChapters(1, 5, unlocked: 2);

        var releases = await Check();
        await Check();

        Assert.Equal("2", releases.Single().ReleaseId);
        Assert.Empty(_tappyToon.Unlocks);
        Assert.Empty(_notBought);
    }

    [Fact]
    public async Task NewChapter_IsBoughtAndReleased()
    {
        await Setup();
        // More than a page, every page has to be cleared from the cache
        _tappyToon.AddChapters(1, 45, unlocked: 45);
        await Check();

        _tappyToon.AddChapters(46, 1);
        ExpireCache();
        var releases = await Check();

        Assert.Equal("46", releases.Single().ReleaseId);

        var unlock = _tappyToon.Unlocks.Single();
        Assert.Equal(ComicId, unlock.GetProperty("comicId").GetInt32());
        Assert.Equal(46, unlock.GetProperty("chapterIds").EnumerateArray().Single().GetInt32());
        Assert.Equal("point", unlock.GetProperty("currency").GetString());
        Assert.Equal(300, unlock.GetProperty("amount").GetInt32());
        Assert.Equal("unlock_single", unlock.GetProperty("unlockOption").GetString());

        var bought = _bought.Single();
        Assert.Equal("• Episode 46 (300 points)", bought.ToMessage());
        // Not the proxied one, it can't be loaded from outside of Mnema
        Assert.Equal("https://image-repository-cdn.tappytoon.com/series/1778/cover.jpg", bought.CoverUrl);
        Assert.Equal("https://image-repository-cdn.tappytoon.com/episode/46/thumbnail.jpg", bought.ChapterCoverUrl);
        Assert.Equal("proxy/tappytoon/covers/episode/46/thumbnail.jpg", Assert.Single(SavedPurchases()).CoverUrl);
        Assert.Empty(_notBought);

        // What the download sees
        var series = await _repository.SeriesInfo(new DownloadRequestDto
        {
            Provider = Provider.TappyToon, Id = ComicId.ToString(), BaseDir = string.Empty, TempTitle = string.Empty, Metadata = [],
        }, CancellationToken.None);
        Assert.Equal("46", series.Chapters[^1].Id);
        Assert.Empty(_backgroundJobClient.ReceivedCalls());

        var purchase = Assert.Single(SavedPurchases());
        Assert.Equal(Provider.TappyToon, purchase.Provider);
        Assert.Equal("46", purchase.ChapterId);
        Assert.Equal(300, purchase.Price);
        Assert.Equal(ChapterPurchaseState.Bought, purchase.State);
    }

    [Fact]
    public async Task SwitchedOff_DoesNothing_AndForgetsProgress()
    {
        await Setup();
        _tappyToon.AddChapters(1, 1);
        await Check();

        await SetAutoPurchase(false);
        _tappyToon.AddChapters(2, 1);
        ExpireCache();
        await Check();

        // Released while it was off
        await SetAutoPurchase(true);
        await Check();

        Assert.Empty(_tappyToon.Unlocks);
        Assert.Empty(_notBought);
    }

    [Fact]
    public async Task LinkedToAnotherSeries_StartsOver()
    {
        await Setup();
        _tappyToon.AddChapters(1, 1);
        await Check();

        var series = _context.MonitoredSeries.Single();
        series.ExternalId = "1665";
        await _context.SaveChangesAsync();

        _tappyToon.AddChapters(2, 5);
        await Check();

        Assert.Empty(_tappyToon.Unlocks);
        Assert.Empty(_notBought);
        Assert.Empty(SavedPurchases());
    }

    [Fact]
    public async Task OverMaximumPurchases_BuysNothing_AndNotifiesOnce()
    {
        await Setup(maxPurchases: 2);
        _tappyToon.AddChapters(1, 1);
        await Check();

        _tappyToon.AddChapters(2, 3);
        ExpireCache();
        await Check();
        ExpireCache();
        await Check();

        Assert.Empty(_tappyToon.Unlocks);
        Assert.Equal(["Episode 2", "Episode 3", "Episode 4"], _notBought.Single().Chapters.Select(c => c.Title));

        // Those that weren't bought don't count for the next check
        _tappyToon.AddChapters(5, 1);
        ExpireCache();
        await Check();

        Assert.Equal([5], _tappyToon.UnlockedIds);
    }

    [Fact]
    public async Task UpToMaximumPurchases_BuysAll()
    {
        await Setup(maxPurchases: 2);
        _tappyToon.AddChapters(1, 1);
        await Check();

        _tappyToon.AddChapters(2, 2);
        ExpireCache();
        await Check();

        Assert.Equal([2, 3], _tappyToon.UnlockedIds);
        Assert.Equal(2, _bought.Single().Chapters.Count);
        Assert.Empty(_notBought);
    }

    [Fact]
    public async Task MaximumPurchases_DefaultsToOne()
    {
        await Setup();
        _tappyToon.AddChapters(1, 1);
        await Check();

        _tappyToon.AddChapters(2, 2);
        ExpireCache();
        await Check();

        Assert.Empty(_tappyToon.Unlocks);
        Assert.Equal(2, _notBought.Single().Chapters.Count);
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData(0, true)]
    [InlineData(300, true)]
    [InlineData(299, false)]
    public async Task MaximumPrice_IsRespected(int? maxPrice, bool bought)
    {
        await Setup(maxPrice);
        _tappyToon.AddChapters(1, 1);
        await Check();

        _tappyToon.AddChapters(2, 1);
        ExpireCache();
        await Check();

        Assert.Equal(bought ? 1 : 0, _tappyToon.Unlocks.Count);
        Assert.Equal(bought ? 0 : 1, _notBought.Count);
    }

    [Fact]
    public async Task TooManyChapters_ListsTheReasonOnce()
    {
        await Setup(maxPurchases: 2);
        _tappyToon.AddChapters(1, 1, unlocked: 1);
        await Check();

        _tappyToon.AddChapters(2, 27);
        ExpireCache();
        await Check();

        var notBought = _notBought.Single();
        Assert.Equal("""
            27 new chapters is more than your maximum of 2
            • Episode 2 (300 points)
            • Episode 3 (300 points)
            …and 25 more
            """, notBought.ToMessage(2), ignoreLineEndingDifferences: true);
        Assert.Equal(27 * 300, notBought.TotalPrice);
        Assert.NotNull(notBought.CoverUrl);
        Assert.Null(notBought.ChapterCoverUrl);

        var job = (Job)Assert.Single(_backgroundJobClient.ReceivedCalls()).GetArguments()[0]!;
        Assert.Equal(nameof(IMonitoredSeriesService.RefreshMetadata), job.Method.Name);
    }

    [Fact]
    public async Task SeriesInfo_OnlyIncludesLockedChapters_WhenAskedFor()
    {
        await Setup();
        _tappyToon.AddChapters(1, 3, unlocked: 1);
        _tappyToon.AddChapters(4, 1, accessible: false);

        var series = await SeriesInfo(includeLocked: false);
        Assert.Equal("proxy/tappytoon/covers/series/1778/wide.jpg", series.BackgroundUrl);

        var chapter = Assert.Single(series.Chapters);
        Assert.Equal("1", chapter.Id);

        var chapters = (await SeriesInfo(includeLocked: true)).Chapters;
        Assert.Equal(["1", "2", "3"], chapters.Select(c => c.Id));
        Assert.Equal([false, true, true], chapters.Select(c => c.IsLocked));
        Assert.Equal([null, 300, 300], chapters.Select(c => c.Price));
        Assert.Equal("proxy/tappytoon/covers/episode/2/thumbnail.jpg", chapters[1].ThumbnailUrl);
        // Downloads would use it as cover page
        Assert.All([chapter, .. chapters], c => Assert.Null(c.CoverUrl));
    }

    [Fact]
    public async Task BuyChapter_IgnoresTheLimits_AndOnlyBuysThatChapter()
    {
        await Setup(maxPrice: 1, maxPurchases: 0);
        _tappyToon.AddChapters(1, 45, unlocked: 1);
        await SeriesInfo(includeLocked: true);

        var purchase = await Buy("42", 300);

        Assert.Equal(ChapterPurchaseState.Bought, purchase.State);
        Assert.Equal([42], _tappyToon.UnlockedIds);
        Assert.Equal(300, _tappyToon.Unlocks.Single().GetProperty("amount").GetInt32());

        var saved = Assert.Single(_context.ChapterPurchases.AsNoTracking());
        Assert.Equal(("42", 300, ChapterPurchaseState.Bought), (saved.ChapterId, saved.Price, saved.State));

        // What the download sees
        Assert.Equal(["1", "42"], (await SeriesInfo(includeLocked: false)).Chapters.Select(c => c.Id));
    }

    [Fact]
    public async Task BuyChapter_SendsTheConfirmedPrice()
    {
        await Setup();
        _tappyToon.AddChapters(1, 1);
        _tappyToon.UnlockResponse = (HttpStatusCode.BadRequest, """{"code":9200}""");

        var purchase = await Buy("1", 250);

        Assert.Equal(250, _tappyToon.Unlocks.Single().GetProperty("amount").GetInt32());
        Assert.Equal((ChapterPurchaseState.NotBought, "The price has changed"), (purchase.State, purchase.FailureReason));
        Assert.Equal(ChapterPurchaseState.NotBought, Assert.Single(_context.ChapterPurchases.AsNoTracking()).State);
    }

    [Fact]
    public async Task BuyChapter_UnlockedOrUnavailable_SpendsNothing()
    {
        await Setup();
        _tappyToon.AddChapters(1, 1, unlocked: 1);
        _tappyToon.AddChapters(2, 1, accessible: false);

        Assert.Equal(ChapterPurchaseState.AlreadyUnlocked, (await Buy("1", 300)).State);
        await Assert.ThrowsAsync<BadRequestException>(() => Buy("2", 300));
        await Assert.ThrowsAsync<BadRequestException>(() => Buy("3", 300));

        Assert.Empty(_tappyToon.Unlocks);
        Assert.Empty(_context.ChapterPurchases);
    }

    private Task<ChapterPurchase> Buy(string chapterId, int price)
    {
        var series = _context.MonitoredSeries.AsNoTracking().Single();

        return _repository.BuyChapter(new ScheduledSeries(series.Id, series.Title, series.ExternalId, series.CoverUrl, series.Metadata),
            chapterId, price, CancellationToken.None);
    }

    private Task<Series> SeriesInfo(bool includeLocked)
    {
        var metadata = new MetadataBag();
        metadata.SetKey(RequestConstants.IncludeLockedChapters, includeLocked);

        return _repository.SeriesInfo(new DownloadRequestDto
        {
            Provider = Provider.TappyToon, Id = ComicId.ToString(), BaseDir = string.Empty, TempTitle = string.Empty, Metadata = metadata,
        }, CancellationToken.None);
    }

    [Theory]
    [InlineData("api/proxy/tappytoon/covers/comics/12/thumbnails/a.jpg", "https://d1ed0vta5mrb00.cloudfront.net/comics/12/thumbnails/a.jpg")]
    [InlineData("https://example.com/a.jpg", "https://example.com/a.jpg")]
    [InlineData("api/proxy/other/a.jpg", null)]
    [InlineData(null, null)]
    public void WithoutProxy_OnlyReturnsPublicUrls(string? coverUrl, string? expected)
    {
        Assert.Equal(expected, TappyToonComic.WithoutProxy(coverUrl));
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, """{"code":9911}""", "Not enough points", ChapterPurchaseState.NotBought)]
    [InlineData(HttpStatusCode.BadRequest, """{"code":9200}""", "The price has changed", ChapterPurchaseState.NotBought)]
    [InlineData(HttpStatusCode.Forbidden, "<html>", "TappyToon refused the purchase (403)", ChapterPurchaseState.NotBought)]
    [InlineData(HttpStatusCode.BadGateway, "<html>", "TappyToon did not confirm the purchase, check your account", ChapterPurchaseState.Pending)]
    [InlineData(HttpStatusCode.OK, """{"chapterIds":[]}""", "TappyToon did not confirm the purchase, check your account", ChapterPurchaseState.Pending)]
    [InlineData(HttpStatusCode.OK, "<html>", "Something went wrong during the purchase, check your account", ChapterPurchaseState.Pending)]
    public async Task FailedPurchase_NotifiesOnce_AndIsNotRetried(HttpStatusCode status, string body, string reason,
        ChapterPurchaseState state)
    {
        await Setup();
        _tappyToon.AddChapters(1, 1, unlocked: 1);
        await Check();

        _tappyToon.AddChapters(2, 1);
        _tappyToon.UnlockResponse = (status, body);
        ExpireCache();
        var releases = await Check();
        ExpireCache();
        await Check();

        Assert.Equal("1", releases.Single().ReleaseId);
        Assert.Single(_tappyToon.Unlocks);
        Assert.Equal($"{reason}\n• Episode 2 (300 points)", _notBought.Single().ToMessage());
        Assert.Empty(_bought);

        var purchase = Assert.Single(SavedPurchases());
        Assert.Equal(state, purchase.State);
        Assert.Equal(reason, purchase.FailureReason);
    }

    [Fact]
    public async Task LostReply_IsReleasedByTheNextCheck_IfItWasBought()
    {
        await Setup();
        _tappyToon.AddChapters(1, 1, unlocked: 1);
        await Check();

        _tappyToon.AddChapters(2, 1);
        _tappyToon.UnlockResponse = (HttpStatusCode.GatewayTimeout, "");
        ExpireCache();
        Assert.Equal("1", (await Check()).Single().ReleaseId);

        // The cache was cleared by the attempt
        _tappyToon.Chapters[1].IsUserUnlocked = true;
        Assert.Equal("2", (await Check()).Single().ReleaseId);
        Assert.Single(_tappyToon.Unlocks);
    }

    [Fact]
    public async Task AlreadyUnlocked_IsReleasedWithoutNotification()
    {
        await Setup();
        _tappyToon.AddChapters(1, 1, unlocked: 1);
        await Check();

        _tappyToon.AddChapters(2, 1);
        _tappyToon.UnlockResponse = (HttpStatusCode.BadRequest, """{"code":9201}""");
        ExpireCache();
        var releases = await Check();

        Assert.Equal("2", releases.Single().ReleaseId);
        Assert.Empty(_bought);
        Assert.Empty(_notBought);
    }

    [Fact]
    public async Task AnnouncedChapter_IsBoughtOnceReleased()
    {
        await Setup();
        _tappyToon.AddChapters(1, 1);
        _tappyToon.AddChapters(2, 1, accessible: false);
        await Check();
        ExpireCache();
        await Check();
        Assert.Empty(_tappyToon.Unlocks);

        _tappyToon.Chapters[1].IsAccessible = true;
        ExpireCache();
        await Check();

        Assert.Equal([2], _tappyToon.UnlockedIds);
    }

    private IDistributedCache _cache = null!;
    private readonly HashSet<string> _cacheKeys = [];

    private void ExpireCache()
    {
        foreach (var key in _cacheKeys) _cache.Remove(key);
    }

    private List<ChapterPurchase> SavedPurchases()
    {
        var purchases = _context.ChapterPurchases.AsNoTracking().ToList();
        Assert.Single(purchases, p => p.State == ChapterPurchaseState.Baseline);

        return purchases.Where(p => p.State != ChapterPurchaseState.Baseline).ToList();
    }

    private Task<IList<FeedRelease>> Check()
    {
        _context.ChangeTracker.Clear();
        return _repository.GetRecentlyUpdated(CancellationToken.None);
    }

    private async Task SetAutoPurchase(bool enabled)
    {
        _context.ChangeTracker.Clear();
        var series = _context.MonitoredSeries.Single();
        series.Metadata.SetKey(TappyToonPurchaser.AutoPurchase, enabled);
        _context.MonitoredSeries.Update(series);
        await _context.SaveChangesAsync();
    }

    private async Task Setup(int? maxPrice = null, int? maxPurchases = null)
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        _context = context;

        var settings = new ProviderSettings { Provider = Provider.TappyToon };
        if (maxPrice != null) settings.Settings.SetKey(TappyToonPurchaser.MaxPrice, maxPrice.Value);
        if (maxPurchases != null) settings.Settings.SetKey(TappyToonPurchaser.MaxPurchases, maxPurchases.Value);
        context.ProviderSettings.Add(settings);

        var series = new MonitoredSeries
        {
            Id = Guid.NewGuid(),
            Title = "As Dream Lovers",
            Summary = string.Empty,
            BaseDir = "/base",
            CoverUrl = "api/proxy/tappytoon/covers/series/1778/cover.jpg",
            Provider = Provider.TappyToon,
            ExternalId = ComicId.ToString(),
            HardcoverId = string.Empty,
            MangaBakaId = string.Empty,
            TitleOverride = string.Empty,
            Metadata = [],
        };
        series.Metadata.SetKey(TappyToonPurchaser.AutoPurchase, true);
        context.MonitoredSeries.Add(series);
        await context.SaveChangesAsync();

        var connectionService = Substitute.For<IConnectionService>();
        connectionService.CommunicateChaptersPurchased(Arg.Do<ChapterPurchaseInfo>(_bought.Add));
        connectionService.CommunicateChaptersNotPurchased(Arg.Do<ChapterPurchaseInfo>(_notBought.Add));

        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(Arg.Any<string>()).Returns(_ => new HttpClient(_tappyToon, false)
        {
            BaseAddress = new Uri("https://api-global.tappytoon.com/"),
        });

        var scopeFactory = new ServiceCollection()
            .AddSingleton<IUnitOfWork>(unitOfWork)
            .BuildServiceProvider()
            .GetRequiredService<IServiceScopeFactory>();

        var memoryCache = new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions()));
        _cache = Substitute.For<IDistributedCache>();
        _cache.GetAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(c => memoryCache.GetAsync(c.Arg<string>()));
        _cache.SetAsync(Arg.Any<string>(), Arg.Any<byte[]>(), Arg.Any<DistributedCacheEntryOptions>(), Arg.Any<CancellationToken>())
            .Returns(c =>
            {
                _cacheKeys.Add(c.Arg<string>());
                return memoryCache.SetAsync(c.Arg<string>(), c.Arg<byte[]>(), c.Arg<DistributedCacheEntryOptions>());
            });
        _cache.RemoveAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(c => memoryCache.RemoveAsync(c.Arg<string>()));
        _cache.When(c => c.Remove(Arg.Any<string>())).Do(c => memoryCache.Remove(c.Arg<string>()));

        _repository = new TappyToonRepository(Substitute.For<ILogger<TappyToonRepository>>(),
            new TappyToonSession(Substitute.For<ILogger<TappyToonSession>>(), scopeFactory, factory),
            new TappyToonPurchaser(Substitute.For<ILogger<TappyToonPurchaser>>(), scopeFactory, factory, connectionService),
            factory, _cache, _backgroundJobClient, unitOfWork);
    }

    private sealed class FakeTappyToon : HttpMessageHandler
    {
        public List<TappyToonChapter> Chapters { get; } = [];
        public List<JsonElement> Unlocks { get; } = [];
        public (HttpStatusCode Status, string Body)? UnlockResponse { get; set; }

        public IEnumerable<int> UnlockedIds => Unlocks.SelectMany(u => u.GetProperty("chapterIds").EnumerateArray()).Select(e => e.GetInt32());

        public void AddChapters(int firstId, int amount, int unlocked = 0, bool accessible = true)
        {
            Chapters.AddRange(Enumerable.Range(firstId, amount).Select(id => new TappyToonChapter
            {
                Id = id,
                ComicId = ComicId,
                Order = id - 1,
                Title = $"Episode {id}",
                IsUserUnlocked = id <= unlocked,
                IsAccessible = accessible,
                ThumbnailUrl = $"https://image-repository-cdn.tappytoon.com/episode/{id}/thumbnail.jpg",
                Prices = [new TappyToonPrice { Currency = "point", Amount = 300 }],
            }));
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath;

            if (request.Method == HttpMethod.Post)
            {
                Assert.Equal("/unlocks", path);
                var unlock = await request.Content!.ReadFromJsonAsync<JsonElement>(cancellationToken);
                Unlocks.Add(unlock);

                if (UnlockResponse is { } response)
                    return new HttpResponseMessage(response.Status) { Content = new StringContent(response.Body) };

                var ids = unlock.GetProperty("chapterIds").EnumerateArray().Select(e => e.GetInt32()).ToList();
                foreach (var chapter in Chapters.Where(c => ids.Contains(c.Id))) chapter.IsUserUnlocked = true;

                return Json(new { chapterIds = ids });
            }

            if (!path.EndsWith("/chapters"))
                return Json(new { id = ComicId, title = "As Dream Lovers", slug = "slug", longDescription = "", coverImageUrl = "", authors = Array.Empty<object>(), genres = Array.Empty<object>(), majorLabels = Array.Empty<string>(), images = new Dictionary<string, object> { ["cover/wide_wo"] = new { url = "https://image-repository-cdn.tappytoon.com/series/1778/wide.jpg" } } });

            var cursor = HttpUtility.ParseQueryString(request.RequestUri.Query)["cursor"];
            var after = cursor == null
                ? -1
                : int.Parse(Regex.Match(Encoding.UTF8.GetString(Convert.FromBase64String(cursor)), @"sortKey=(\d+)").Groups[1].Value);

            return Json(Chapters.Where(c => c.Order > after).Take(40));
        }

        private static HttpResponseMessage Json(object value) => new(HttpStatusCode.OK)
        {
            Content = JsonContent.Create(value),
        };
    }
}
