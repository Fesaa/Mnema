using System;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Net.Http.Headers;

namespace Mnema.Providers.Repositories.TappyToon;

internal class TappyToonAuthHandler(TappyToonSession session) : DelegatingHandler
{
    internal const string ApiHost = "api-global.tappytoon.com";
    private const string DeviceUuidHeader = "X-Device-Uuid";

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        // Images are downloaded with the same client, from hosts that shouldn't get the token
        if (!string.Equals(request.RequestUri?.Host, ApiHost, StringComparison.OrdinalIgnoreCase))
            return await base.SendAsync(request, cancellationToken);

        var token = await session.GetTokenAsync(cancellationToken: cancellationToken);
        SetToken(request, token);

        var response = await base.SendAsync(request, cancellationToken);
        if (response.StatusCode != HttpStatusCode.Unauthorized) return response;

        response.Dispose();

        SetToken(request, await session.GetTokenAsync(token, cancellationToken));

        return await base.SendAsync(request, cancellationToken);
    }

    private static void SetToken(HttpRequestMessage request, TappyToonToken token)
    {
        request.Headers.Remove(HeaderNames.Authorization);
        request.Headers.Remove(DeviceUuidHeader);

        request.Headers.TryAddWithoutValidation(HeaderNames.Authorization, token.Authorization);
        request.Headers.TryAddWithoutValidation(DeviceUuidHeader, token.DeviceUuid);
    }
}
