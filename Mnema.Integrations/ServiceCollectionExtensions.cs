using Microsoft.Kiota.Http.HttpClientLibrary.Middleware;
using Microsoft.Extensions.DependencyInjection;
using Mnema.API.Content.Scanning;
using Mnema.API.Settings;
using Mnema.Integrations.Kavita;
using Mnema.Integrations.QBittorrent;
using Mnema.Models.Entities.Content;

namespace Mnema.Integrations;



public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddExternalIntegrations(this IServiceCollection services)
    {
        services.AddHttpClient(QBitClientFactory.HttpClientName);
        services.AddSingleton<IQBitClientFactory, QBitClientFactory>();

        services.AddHttpClient(KavitaApiClientFactory.HttpClientName)
            .AddHttpMessageHandler(() => new HeadersInspectionHandler());
        services.AddSingleton<IKavitaApiClientFactory, KavitaApiClientFactory>();
        services.AddKeyedScoped<IConfigurationProvider, KavitaConfigurationProvider>(IntegrationType.Kavita);
        services.AddKeyedScoped<IIntegrationImporter, KavitaImporter>(IntegrationType.Kavita);

        return services;
    }
}
