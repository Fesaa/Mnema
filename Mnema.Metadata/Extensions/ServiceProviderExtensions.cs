using System.Net.Http.Headers;
using System.Threading.RateLimiting;
using Kavita.AniListNet;
using Lucene.Net.Analysis.Standard;
using Lucene.Net.Index;
using Lucene.Net.Search;
using Lucene.Net.Store;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Net.Http.Headers;
using Mnema.API.Metadata;
using Mnema.API.Scheduling;
using Mnema.API.Settings;
using Mnema.Common;
using Mnema.Common.Http;
using Mnema.Metadata.Hardcover;
using Mnema.Metadata.Hardcover.Generated;
using Mnema.Metadata.Mangabaka;
using Mnema.Models.Enums;
using Mnema.Models.Internal;
using Serilog;
using Directory = System.IO.Directory;
using IConfigurationProvider = Mnema.API.Settings.IConfigurationProvider;
using RateLimiter = System.Threading.RateLimiting.RateLimiter;

namespace Mnema.Metadata.Extensions;

public static class ServiceProviderExtensions
{

    public const string AniListClientName = "AniList";
    private const string HardcoverGraphQlEndpoint = "https://api.hardcover.app/v1/graphql";

    extension(IServiceCollection services)
    {
        public IServiceCollection AddMetadataProviders(IConfiguration cfg, ApplicationConfiguration configuration)
            => services
                .AddHardcoverServices(cfg, configuration)
                .AddMangabakaServices(cfg, configuration)
                .AddAniListServices(cfg);

        private IServiceCollection AddHardcoverServices(IConfiguration cfg, ApplicationConfiguration configuration)
        {
            services.AddKeyedScoped<IConfigurationProvider, HardcoverMetadataConfiguration>(MetadataProvider.Hardcover);

            var hardCoverToken = cfg.GetSection("Authentication").GetValue<string>("Hardcover");
            if (string.IsNullOrEmpty(hardCoverToken))
            {
                Log.Logger.Warning($"No authentication token configured for {nameof(MetadataProvider.Hardcover)}, hardcover services will not be available");

                services.AddKeyedScoped<IMetadataProviderService, NoOpMetadataService>(MetadataProvider.Hardcover);
                return services;
            }

            services.AddKeyedScoped<IMetadataProviderService, HardcoverMetadataService>(MetadataProvider.Hardcover);
            services.AddHttpClient(HardcoverClient.ClientName, client =>
            {
                client.BaseAddress = new Uri(HardcoverGraphQlEndpoint);
                client.Timeout = TimeSpan.FromSeconds(30);
                client.DefaultRequestHeaders.Add(HeaderNames.UserAgent, BuildInfo.AppIdentifier);
                client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", hardCoverToken);
            });
            services.AddHardcoverClient();
            services.AddHasuraScalars();

            return services;
        }

        private IServiceCollection AddAniListServices(IConfiguration cfg)
        {
            var token = cfg.GetSection("Authentication").GetValue<string>("AniList");

            // https://docs.anilist.co/guide/rate-limiting
            services.AddKeyedSingleton<RateLimiter>(AniListClientName, (_, _) =>
                new TokenBucketRateLimiter(new TokenBucketRateLimiterOptions
                {
                    TokenLimit = 5,
                    TokensPerPeriod = 1,
                    ReplenishmentPeriod = TimeSpan.FromSeconds(2.5),
                    AutoReplenishment = true,
                    QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                    QueueLimit = 100,
                }));

            services.AddHttpClient(AniListClientName, client =>
                {
                    client.Timeout = TimeSpan.FromSeconds(30);
                    client.DefaultRequestHeaders.Add(HeaderNames.UserAgent, BuildInfo.AppIdentifier);

                    if (!string.IsNullOrEmpty(token))
                        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
                })
                .AddHttpMessageHandler(sp => new RateLimitingHandler( sp.GetRequiredKeyedService<RateLimiter>(AniListClientName)));

            services.AddTransient(sp => new AniClient(sp.GetRequiredService<IHttpClientFactory>().CreateClient(AniListClientName)));

            return services;
        }

        private IServiceCollection AddMangabakaServices(IConfiguration cfg, ApplicationConfiguration configuration)
        {
            services.AddScoped<IScheduled, MangabakaScheduler>();
            services.AddScoped<IMangabakaMetadataService, MangabakaMetadataService>();
            services.AddKeyedScoped<IMetadataProviderService>(MetadataProvider.Mangabaka,
                (s, _) => s.GetRequiredService<IMangabakaMetadataService>());
            services.AddKeyedScoped<IConfigurationProvider, MangaBakaMetadataConfiguration>(MetadataProvider.Mangabaka);

            var connectionString = MangabakaScheduler.ConnectionString(configuration);
            services.AddDbContextPool<MangabakaDbContext>(options =>
            {
                options.UseSqlite(connectionString, builder =>
                {
                    builder.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery);
                });
                options.UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking);
                options.EnableDetailedErrors();
                options.EnableSensitiveDataLogging();
            });

            var dir = Path.Join(configuration.PersistentStorage, MangabakaScheduler.LuceneIndexName);
            if (!Directory.Exists(dir))
                Directory.CreateDirectory(dir);

            var mangabakaLuceneDir = FSDirectory.Open(dir);

            services.AddKeyedSingleton<FSDirectory>(MetadataProvider.Mangabaka,
                (_, _)  => mangabakaLuceneDir);
            services.AddKeyedSingleton<SearcherManager>(MetadataProvider.Mangabaka, (sp, _) =>
            {
                var fsDir = sp.GetRequiredKeyedService<FSDirectory>(MetadataProvider.Mangabaka);

                if (!DirectoryReader.IndexExists(fsDir))
                {
                    var config = new IndexWriterConfig(MangabakaScheduler.Version, new StandardAnalyzer(MangabakaScheduler.Version));
                    using var writer = new IndexWriter(fsDir, config);
                    writer.Commit(); // This creates the initial 'segments' file
                }

                return new SearcherManager(fsDir, null);
            });

            services.AddKeyedSingleton<RateLimiter>(MetadataProvider.Mangabaka, (_, _) =>
                new TokenBucketRateLimiter(new TokenBucketRateLimiterOptions
                {
                    TokenLimit = 20,
                    TokensPerPeriod = 2,
                    ReplenishmentPeriod = TimeSpan.FromSeconds(1),
                    AutoReplenishment = true,
                    QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                    QueueLimit = 500,
                }));

            services.AddHttpClient(nameof(MetadataProvider.Mangabaka), client =>
                {
                    client.BaseAddress = new Uri("https://api.mangabaka.org");
                    client.Timeout = TimeSpan.FromSeconds(30);
                    client.DefaultRequestHeaders.Add(HeaderNames.UserAgent, BuildInfo.AppIdentifier);
                })
                .AddHttpMessageHandler(sp => new RateLimitingHandler(
                    sp.GetRequiredKeyedService<RateLimiter>(MetadataProvider.Mangabaka)));

            return services;
        }
    }
}
