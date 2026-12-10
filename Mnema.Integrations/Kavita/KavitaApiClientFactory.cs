using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Mnema.API.Data;
using Mnema.Models.Entities.Content;

namespace Mnema.Integrations.Kavita;

/// <summary>
///     Kavita connections are configured at runtime by the user, so clients are created per connection
/// </summary>
public interface IKavitaApiClientFactory
{
    Task<IKavitaApiClient?> Create(CancellationToken ct = default);
}

internal sealed class KavitaApiClientFactory(IHttpClientFactory httpClientFactory, IServiceScopeFactory scopeFactory) : IKavitaApiClientFactory
{
    public const string HttpClientName = "kavita";

    public async Task<IKavitaApiClient?> Create(CancellationToken ct = default)
    {
        using var scope = scopeFactory.CreateScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        var kavitaIntegration = await unitOfWork.IntegrationRepository.GetIntegrationAsync(IntegrationType.Kavita, ct);
        if (kavitaIntegration == null) return null;

        var baseUrl = kavitaIntegration.Metadata.GetKey(KavitaConfigurationProvider.UrlKey);
        var apiKey = kavitaIntegration.Metadata.GetKey(KavitaConfigurationProvider.ApiKey);
        if (string.IsNullOrEmpty(apiKey) || string.IsNullOrEmpty(baseUrl))
        {
            return null;
        }

        return new KavitaApiClient(httpClientFactory.CreateClient(HttpClientName), baseUrl, apiKey, kavitaIntegration.Metadata);
    }
}
