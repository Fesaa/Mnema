using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Mnema.API.Data;
using Mnema.Common;
using Mnema.Models.Entities.Content;
using Mnema.Models.GenericForms;

namespace Mnema.Integrations.QBittorrent;

public static class QBitConfiguration
{
    [FormField, FormIsUrl, FormRequired]
    public static readonly IMetadataKey<string?> UrlKey = MetadataKeys.OptionalString("url");
    [FormField, FormRequired]
    public static readonly IMetadataKey<string?> ApiKey = MetadataKeys.OptionalString("apiKey");
}

public interface IQBitClientFactory
{
    Task<IQBitClient?> Create(CancellationToken ct = default);

    IQBitClient? Create(MetadataBag metadata);
}

internal sealed class QBitClientFactory(
    ILogger<QBitClientFactory> logger,
    IHttpClientFactory httpClientFactory,
    IServiceScopeFactory scopeFactory) : IQBitClientFactory
{
    public const string HttpClientName = "qbittorrent";

    public async Task<IQBitClient?> Create(CancellationToken ct = default)
    {
        using var scope = scopeFactory.CreateScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        var integration = await unitOfWork.IntegrationRepository.GetIntegrationAsync(IntegrationType.QBittorrent, ct);
        if (integration == null) return null;

        if (integration.IsFailed)
        {
            logger.LogTrace("Integration {Id} is in a failed state until {Until}", integration.Id, integration.FailedAt?.AddHours(1));
            return null;
        }

        return Create(integration.Metadata, IntegrationLocker.For(scopeFactory, integration.Id));
    }

    public IQBitClient? Create(MetadataBag metadata) => Create(metadata, null);

    private IQBitClient? Create(MetadataBag metadata, Func<string, Task>? lockIntegration)
    {
        var url = metadata.GetKey(QBitConfiguration.UrlKey);
        var apiKey = metadata.GetKey(QBitConfiguration.ApiKey);
        if (string.IsNullOrEmpty(url) || string.IsNullOrEmpty(apiKey))
        {
            return null;
        }

        return new QBitClient(httpClientFactory.CreateClient(HttpClientName), url, apiKey, lockIntegration);
    }
}
