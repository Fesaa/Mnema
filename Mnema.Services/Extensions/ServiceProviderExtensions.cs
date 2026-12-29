using System;
using System.Linq;
using System.Reflection;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Net.Http.Headers;
using Mnema.API.Activities;
using Mnema.API.Auth;
using Mnema.API.Connections;
using Mnema.API.Content.Covers;
using Mnema.API.Content.Downloads;
using Mnema.API.Content.Parsing;
using Mnema.API.Content.Providers;
using Mnema.API.Content.Releases;
using Mnema.API.Content.Scanning;
using Mnema.API.Images;
using Mnema.API.Localization;
using Mnema.API.Metadata;
using Mnema.API.Monitoring;
using Mnema.API.Notifications;
using Mnema.API.Pages;
using Mnema.API.Scheduling;
using Mnema.API.Search;
using Mnema.API.Settings;
using Mnema.Common;
using Mnema.Common.Extensions;
using Mnema.Common.Http;
using Mnema.Models.Entities;
using Mnema.Models.Enums;
using Mnema.Services.Activities;
using Mnema.Services.Connections;
using Mnema.Services.Covers;
using Mnema.Services.Hubs;
using Mnema.Services.Localization;
using Mnema.Services.Parsing;
using Mnema.Services.Releases;
using Mnema.Services.Scheduled;
using Mnema.Services.Store;

namespace Mnema.Services.Extensions;

public static class ServiceProviderExtensions
{
    public static IServiceCollection AddMnemaServices(this IServiceCollection services, bool authDisabled)
    {
        if (!authDisabled)
        {
            services.AddSingleton<TicketSerializer>();
            services.AddSingleton<ITicketStore, CustomTicketStore>();
        }

        services.AddScheduled();

        services.AddScoped<ISettingsService, SettingsService>();
        services.AddSingleton<ILocalizationService, LocalizationService>();
        services.AddScoped<IPagesService, PageService>();
        services.AddScoped<ISearchService, SearchService>();
        services.AddScoped<IUrlParserService, UrlParserService>();
        services.AddScoped<IDownloadService, DownloadService>();
        services.AddSingleton<IMessageService, MessageService>();
        services.AddSingleton<IActivityService, ActivityService>();
        services.AddSingleton<IAcquisitionTracker, AcquisitionTracker>();
        services.AddReleaseHandlers();
        services.AddScoped<IImageService, ImageService>();
        services.AddScoped<IIntegrationService, IntegrationService>();
        services.AddScoped<IParserService, ParserService>();
        services.AddSingleton<IReleaseNameParser, ReleaseNameParser>();
        services.AddScoped<INamingService, NamingService>();
        services.AddScoped<IMetadataResolver, MetadataResolver>();
        services.AddScoped<IMonitoredSeriesService, MonitoredSeriesService>();
        services.AddScoped<ICoverService, CoverService>();
        services.AddCoverGenerators();
        services.AddScoped<IChapterCombineService, ChapterCombineService>();
        services.AddScoped<IAuthKeyService, AuthKeyService>();
        services.AddScoped<ICalendarService, CalendarService>();
        services.AddScoped<IProviderSettingsService, ProviderSettingsService>();
        services.AddScoped<IGroupedReleaseDetector, GroupedReleaseDetector>();
        services.AddScoped<IPasswordService, PasswordService>();
        services.AddScoped<IImportReviewService, ImportReviewService>();
        services.AddScoped<IImportRunService, ImportRunService>();
        services.AddScoped<IEpubMetadataService, EpubMetadataService>();

        services.AddScoped<IVersionService, VersionService>();

        services.AddKeyedSingleton<RateLimiter>(VersionService.HttpClientName, (_, _) =>
            new TokenBucketRateLimiter(new TokenBucketRateLimiterOptions
            {
                TokenLimit = 10,
                TokensPerPeriod = 1,
                ReplenishmentPeriod = TimeSpan.FromSeconds(72),
                AutoReplenishment = true,
                QueueLimit = 0,
            }));
        services.AddHttpClient(VersionService.HttpClientName, builder =>
        {
            builder.BaseAddress = new Uri("https://api.github.com");
            builder.DefaultRequestHeaders.Add("X-GitHub-Api-Version", "2026-03-10");
            builder.DefaultRequestHeaders.Add("Accept", "application/vnd.github.v3+json");
            builder.DefaultRequestHeaders.Add(HeaderNames.UserAgent, BuildInfo.AppIdentifier);
        }).AddHttpMessageHandler(sp => new RateLimitingHandler(
            sp.GetRequiredKeyedService<RateLimiter>(VersionService.HttpClientName)));

        #region External Connection

        services.AddScoped<IConnectionService, ConnectionService>();
        services.AddKeyedScoped<IConnectionHandlerService, DiscordConnectionService>(
            ConnectionType.Discord);
        services.AddKeyedScoped<IConnectionHandlerService, KavitaConnectionService>(
            ConnectionType.Kavita);
        services.AddKeyedScoped<IConnectionHandlerService, NativeConnectionService>(
            ConnectionType.Native);

        #endregion

        return services;
    }

    public static void MapMnema(this IEndpointRouteBuilder builder)
    {
        builder.MapHub<MessageHub>("/ws");
    }

    private static void AddReleaseHandlers(this IServiceCollection services)
    {
        services.AddScoped<ReleaseDownloader>();
        services.AddScoped<TorrentReleaseInspector>();
        services.AddScoped<IReleaseProfileService, ReleaseProfileService>();
        services.AddScoped<IUpgradeService, UpgradeService>();

        foreach (var provider in Enum.GetValues<Provider>())
        {
            if (provider == Provider.Nyaa)
            {
                services.AddKeyedScoped<IReleaseHandler, TorrentReleaseHandler>(provider);
                services.AddKeyedScoped<IManualReleaseHandler, TorrentReleaseHandler>(provider);
            }
            else
            {
                services.AddKeyedScoped<IReleaseHandler, DirectReleaseHandler>(provider);
            }
        }
    }

    private static void AddCoverGenerators(this IServiceCollection services)
    {
        services.AddKeyedSingleton<ICoverGenerator, EditorialCoverGenerator>(ImageFallbackStyle.Editorial);
        services.AddKeyedSingleton<ICoverGenerator, MangaCoverGenerator>(ImageFallbackStyle.Manga);
        services.AddKeyedSingleton<ICoverGenerator, LandscapeCoverGenerator>(ImageFallbackStyle.Landscape);
        services.AddKeyedSingleton<ICoverGenerator, ClothboundCoverGenerator>(ImageFallbackStyle.Clothbound);
        services.AddKeyedSingleton<ICoverGenerator, BauhausCoverGenerator>(ImageFallbackStyle.Bauhaus);
    }

    private static void AddScheduled(this IServiceCollection services)
    {
        var scheduledTypes = Assembly.GetAssembly(typeof(ServiceProviderExtensions))?
            .GetTypes()
            .Where(type =>
                type is { IsClass: true, IsAbstract: false } &&
                typeof(IScheduled).IsAssignableFrom(type))
            .ToList();

        foreach (var type in (scheduledTypes ?? []).Where(type => typeof(IScheduled).IsAssignableFrom(type)))
        {
            services.AddScoped(typeof(IScheduled), type);
        }
    }
}
