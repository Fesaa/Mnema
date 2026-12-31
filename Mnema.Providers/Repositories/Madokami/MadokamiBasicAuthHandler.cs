using System;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Caching.Distributed;
using Mnema.API.Data;
using Mnema.Common.Exceptions;
using Mnema.Models.Entities.Content;
using Mnema.Models.Enums;

namespace Mnema.Providers.Repositories.Madokami;

internal class MadokamiBasicAuthHandler(IUnitOfWork unitOfWork, IDistributedCache cache): DelegatingHandler
{

    private static readonly DistributedCacheEntryOptions CacheEntryOptions = new() { AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(10) };

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        string authHeader;
        var cachedHeader = await cache.GetStringAsync(MadokamiRepository.BasicAuthCacheKey, cancellationToken);
        if (!string.IsNullOrEmpty(cachedHeader))
        {
            authHeader = cachedHeader;
        }
        else
        {
            authHeader = await GetAuthHeader(cancellationToken);
            await cache.SetStringAsync(MadokamiRepository.BasicAuthCacheKey, authHeader, CacheEntryOptions, cancellationToken);
        }

        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", authHeader);

        return await base.SendAsync(request, cancellationToken);
    }

    private async Task<string> GetAuthHeader(CancellationToken cancellationToken)
    {
        var settings =
            await unitOfWork.ProviderSettingsRepository.GetSettingsForProvider(Provider.MadoKami,
                cancellationToken);

        if (settings == null)
        {
            throw new BadRequestException("errors.providers.madokami-not-configured");
        }

        var username = settings.Settings.GetKey(MadokamiRepository.BasicAuthUsername);
        var password = settings.Settings.GetKey(MadokamiRepository.BasicAuthPassword);

        if (string.IsNullOrEmpty(username) || string.IsNullOrEmpty(password))
        {
            throw new BadRequestException("errors.providers.madokami-credentials-missing");
        }

        return Convert.ToBase64String(Encoding.UTF8.GetBytes($"{username}:{password}"));
    }
}
