using System;
using System.Net.Http;
using System.Threading.RateLimiting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Net.Http.Headers;
using Mnema.API.Content.Downloads;
using Mnema.API.Content.Providers;
using Mnema.API.Content.Scanning;
using Mnema.API.Metadata;
using Mnema.API.Scheduling;
using Mnema.API.Settings;
using Mnema.Common;
using Mnema.Common.Http;
using Mnema.Integrations.QBittorrent;
using Mnema.Models.Entities.Content;
using Mnema.Models.Enums;
using Mnema.Providers.Cleanup;
using Mnema.Providers.Dynasty;
using Mnema.Providers.Managers.Dropped;
using Mnema.Providers.Managers.Publication;
using Mnema.Providers.Managers.QBit;
using Mnema.Providers.Mangadex;
using Mnema.Providers.Repositories;
using Mnema.Providers.Repositories.AthreaScans;
using Mnema.Providers.Repositories.Madokami;
using Mnema.Providers.Repositories.Manhwaus;
using Mnema.Providers.Repositories.Nyaa;
using Mnema.Providers.Repositories.TappyToon;
using Mnema.Providers.Services;
using Mnema.Providers.Webtoon;
using QBitContentManager = Mnema.Providers.Managers.QBit.QBitContentManager;

namespace Mnema.Providers.Extensions;

public static class ServiceProviderExtensions
{
    extension(IServiceCollection services)
    {
        public void AddProviders()
        {
            services.AddScoped<IMetadataService, MetadataService>();
            services.AddScoped<IScannerService, ScannerService>();
            services.AddScoped<IUploadService, UploadService>();
            services.AddScoped<IDirectoryImporter, DirectoryImporter>();
            services.AddScoped<ICleanupService, CleanupService>();
            services.AddScoped<PublicationCleanupService>();
            services.AddScoped<RawFileCleanupService>();
            services.AddKeyedScoped<ICleanupService>(ICleanupService.RawFileCleanupServiceKey, (s, _) => s.GetRequiredService<RawFileCleanupService>());
            services.AddScoped<IFormatHandler, ArchiveFormatHandler>();
            services.AddScoped<IFormatHandler, EpubFormatHandler>();
            services.AddScoped<NoOpRepository>();

            #region qBit Torrent

            services.AddSingleton<QBitContentManager>();
            services.AddKeyedSingleton<IConfigurationProvider>(IntegrationType.QBittorrent,
                (s, _) => s.GetRequiredService<QBitContentManager>());
            services.AddHostedService<TorrentWatcherService>();

            #endregion

            #region Nyaa

            services.AddKeyedSingleton<IContentManager>(Provider.Nyaa,
                (s, _) => s.GetRequiredService<QBitContentManager>());
            services.AddScoped<NyaaRepository>();
            services.AddKeyedScoped<IContentRepository>(Provider.Nyaa,
                (s, _) => s.GetRequiredService<NyaaRepository>());

            services.AddKeyedSingleton<RateLimiter>(Provider.Nyaa, (_, _) =>
                new TokenBucketRateLimiter(new TokenBucketRateLimiterOptions
                {
                    TokenLimit = 5,
                    TokensPerPeriod = 1,
                    ReplenishmentPeriod = TimeSpan.FromSeconds(1),
                    AutoReplenishment = true,
                    QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                    QueueLimit = 500,
                }));

            // Used for searches, and the torrent files
            services.AddHttpClient(nameof(Provider.Nyaa), ConfigureDefaultClient("https://nyaa.si"))
                .AddHttpMessageHandler(sp => new RateLimitingHandler(
                    sp.GetRequiredKeyedService<RateLimiter>(Provider.Nyaa)));

            #endregion

            #region Mangadex

            services.AddKeyedSingleton<IContentManager, PublicationManager>(Provider.Mangadex);
            services.AddRepository<MangadexRepository>(Provider.Mangadex);
            services.AddKeyedScoped<IPreDownloadHook, LoadVolumesHook>(Provider.Mangadex);
            services.AddKeyedScoped<IIoHandler, ImageIoWorker>(Provider.Mangadex);
            services.AddKeyedScoped<IConfigurationProvider, MangadexConfigurationProvider>(Provider.Mangadex);

            services.AddHttpClient(nameof(Provider.Mangadex), ConfigureDefaultClient("https://api.mangadex.org"));

            #endregion

            #region Weebdex

            #pragma warning disable CS0618
            services.AddKeyedSingleton<IContentManager, NoOpContentManager>(Provider.Weebdex);
            services.AddRepository<NoOpRepository>(Provider.Weebdex);
            #pragma warning restore CS0618

            #endregion

            #region Webtoons

            services.AddKeyedSingleton<IContentManager, PublicationManager>(Provider.Webtoons);
            services.AddRepository<WebtoonRepository>(Provider.Webtoons);
            services.AddKeyedScoped<IIoHandler, ImageIoWorker>(Provider.Webtoons);

            services.AddHttpClient(nameof(Provider.Webtoons), client =>
            {
                client.BaseAddress = new Uri("https://www.webtoons.com");
                client.Timeout = TimeSpan.FromSeconds(30);
                client.DefaultRequestHeaders.Add(HeaderNames.UserAgent, BuildInfo.AppIdentifier);
                client.DefaultRequestHeaders.Add(HeaderNames.Referer, "https://www.webtoons.com/");
            });

            #endregion

            #region Dynasty

            services.AddKeyedSingleton<IContentManager, PublicationManager>(Provider.Dynasty);
            services.AddRepository<DynastyRepository>(Provider.Dynasty);
            services.AddKeyedScoped<IIoHandler, ImageIoWorker>(Provider.Dynasty);

            services.AddHttpClient(nameof(Provider.Dynasty), ConfigureDefaultClient("https://dynasty-scans.com/"));

            services.AddScoped<IScheduled, ProviderJobScheduler>();

            #endregion

            #region Bato

            #pragma warning disable CS0618
            services.AddKeyedSingleton<IContentManager, NoOpContentManager>(Provider.Bato);
            services.AddRepository<NoOpRepository>(Provider.Bato);
            #pragma warning restore CS0618

            #endregion

            #region Comix

            #pragma warning disable CS0618
            services.AddKeyedSingleton<IContentManager, PublicationManager>(Provider.Comix);
            services.AddRepository<NoOpRepository>(Provider.Comix);
            #pragma warning restore CS0618

            #endregion

            #region Kagane

            #pragma warning disable CS0618
            services.AddKeyedSingleton<IContentManager, PublicationManager>(Provider.Kagane);
            services.AddRepository<NoOpRepository>(Provider.Kagane);
            #pragma warning restore CS0618

            #endregion

            #region Madokami

            services.AddKeyedSingleton<IContentManager, PublicationManager>(Provider.MadoKami);
            services.AddRepository<MadokamiRepository>(Provider.MadoKami);
            services.AddKeyedScoped<IIoHandler, FileIoWorker>(Provider.MadoKami);

            services.AddTransient<MadokamiBasicAuthHandler>();
            services.AddHttpClient(nameof(Provider.MadoKami), ConfigureDefaultClient("https://manga.madokami.al/"))
                .AddHttpMessageHandler<MadokamiBasicAuthHandler>();

            services.AddKeyedScoped<IConfigurationProvider, MadokamiRepository>(Provider.MadoKami);

            #endregion

            #region AthreaScans

            services.AddKeyedSingleton<IContentManager, PublicationManager>(Provider.AthreaScans);
            services.AddRepository<AthreaScansRepository>(Provider.AthreaScans);
            services.AddKeyedScoped<IIoHandler, ImageIoWorker>(Provider.AthreaScans);
            services.AddHttpClient(nameof(Provider.AthreaScans), ConfigureDefaultClient("https://athreascans.com/"));

            #endregion

            #region TopManhuaFan

            services.AddKeyedSingleton<IContentManager, PublicationManager>(Provider.TopManhuaFan);
            services.AddRepository<TopManhuaFanRepository>(Provider.TopManhuaFan);
            services.AddKeyedScoped<IIoHandler, ImageIoWorker>(Provider.TopManhuaFan);
            services.AddHttpClient(nameof(Provider.TopManhuaFan), ConfigureDefaultClient("https://www.topmanhua.fan/",
                "Mozilla/5.0 (Macintosh; Intel Mac OS X 10.15; rv:157.0) Gecko/20100101 Firefox/157.0",
                "https://www.topmanhua.fan/"));

            #endregion

            #region Manhwaus

            services.AddKeyedSingleton<IContentManager, PublicationManager>(Provider.Manhwaus);
            services.AddRepository<ManhwausRepository>(Provider.Manhwaus);
            services.AddKeyedScoped<IIoHandler, ImageIoWorker>(Provider.Manhwaus);
            services.AddHttpClient(nameof(Provider.Manhwaus), ConfigureDefaultClient("https://manhwaus.net"));

            #endregion

            #region TappyToon

            services.AddKeyedSingleton<IContentManager, PublicationManager>(Provider.TappyToon);
            services.AddRepository<TappyToonRepository>(Provider.TappyToon);
            services.AddKeyedScoped<IIoHandler, ImageIoWorker>(Provider.TappyToon);
            services.AddKeyedScoped<IConfigurationProvider, TappyToonRepository>(Provider.TappyToon);

            services.AddSingleton<TappyToonSession>();
            services.AddScoped<TappyToonPurchaser>();
            services.AddTransient<TappyToonAuthHandler>();
            services.AddHttpClient(nameof(Provider.TappyToon), ConfigureDefaultClient($"https://{TappyToonAuthHandler.ApiHost}/"))
                .AddHttpMessageHandler<TappyToonAuthHandler>();
            services.AddHttpClient(TappyToonSession.HttpClientName, ConfigureDefaultClient("https://www.tappytoon.com/"))
                .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { UseCookies = false });

            #endregion

            services.AddKeyedScoped<IContentManager, DroppedContentManager>(Provider.GenericFile);
        }

        private void AddRepository<T>(Provider provider)
            where T : class, IRepository
        {
            services.AddScoped<T>();
            services.AddKeyedScoped<IContentRepository>(provider,
                (s, _) => s.GetRequiredService<T>());
            services.AddKeyedScoped<IRepository>(provider,
                (s, _) => s.GetRequiredService<T>());
        }
    }

    private static Action<HttpClient> ConfigureDefaultClient(string uri, string? userAgent = null, string? referer = null)
    {
        return client =>
        {
            client.BaseAddress = new Uri(uri);
            // Higher than 30s, so it's higher than default wait time for rate limit retry
            client.Timeout = TimeSpan.FromSeconds(45);
            client.DefaultRequestHeaders.Add(HeaderNames.UserAgent, userAgent ?? BuildInfo.AppIdentifier);
            if (referer != null)
                client.DefaultRequestHeaders.Add(HeaderNames.Referer, referer);
        };
    }
}
