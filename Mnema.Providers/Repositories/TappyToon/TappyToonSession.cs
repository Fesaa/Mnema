using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Net.Http.Headers;
using Mnema.API.Data;
using Mnema.Common;
using Mnema.Common.Exceptions;
using Mnema.Models.Enums;
using Mnema.Providers.Extensions;

namespace Mnema.Providers.Repositories.TappyToon;

public sealed record TappyToonToken(string Authorization, string DeviceUuid);

public sealed class TappyToonSession(ILogger<TappyToonSession> logger, IServiceScopeFactory scopeFactory, IHttpClientFactory httpClientFactory)
{
    public const string HttpClientName = "TappyToon.Session";

    public static readonly IMetadataKey<string> SessionCookie = MetadataKeys.String("sessionCookie");
    public static readonly IMetadataKey<string> DeviceCookie = MetadataKeys.String("deviceCookie");

    private const string SessionCookieName = "__TST__";
    private const string DeviceCookieName = "__DEVICE__";
    private const string TokenPage = "en/comics/discover";
    private const string GuestGrantType = "client_credential";

    private readonly SemaphoreSlim _lock = new(1, 1);
    private TappyToonToken? _token;

    public async Task<TappyToonToken> GetTokenAsync(TappyToonToken? rejected = null, CancellationToken cancellationToken = default)
    {
        await _lock.WaitAsync(cancellationToken);
        try
        {
            // By reference, the site may hand out the same token again
            if (_token != null && !ReferenceEquals(_token, rejected)) return _token;

            return await LoadToken(cancellationToken);
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task RefreshAsync(CancellationToken cancellationToken)
    {
        await _lock.WaitAsync(cancellationToken);
        try
        {
            await LoadToken(cancellationToken);
        }
        finally
        {
            _lock.Release();
        }
    }

    private async Task<TappyToonToken> LoadToken(CancellationToken cancellationToken)
    {
        _token = null;

        var (sessionCookie, deviceCookie) = await GetCookies(cancellationToken);
        if (string.IsNullOrEmpty(sessionCookie))
            throw new MnemaException($"TappyToon isn't configured, add your {SessionCookieName} cookie in the provider settings");

        var cookies = $"{SessionCookieName}={sessionCookie}";
        if (!string.IsNullOrEmpty(deviceCookie))
            cookies += $"; {DeviceCookieName}={deviceCookie}";

        using var request = new HttpRequestMessage(HttpMethod.Get, TokenPage);
        request.Headers.TryAddWithoutValidation(HeaderNames.Cookie, cookies);

        using var response = await httpClientFactory.CreateClient(HttpClientName).SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();

        // Throws for guests. Their cookies must not replace the ones we have
        var token = ParseToken(await response.Content.ReadAsStringAsync(cancellationToken));

        await SaveCookies(response);

        logger.LogDebug("Loaded a new TappyToon token");

        return _token = token;
    }

    private static TappyToonToken ParseToken(string html)
    {
        var json = html.ToHtmlDocument().DocumentNode
            .SelectSingleNode("//script[@id='__NEXT_DATA__']")?.InnerText;
        if (string.IsNullOrEmpty(json))
            throw new MnemaException("Failed to find the TappyToon token, the website may have changed");

        try
        {
            using var document = JsonDocument.Parse(json);
            var state = document.RootElement.GetProperty("props").GetProperty("initialState");

            if (state.GetProperty("oauth2").GetProperty("grantType").GetString() == GuestGrantType)
                throw new MnemaException($"Your TappyToon login has expired, add a new {SessionCookieName} cookie in the provider settings");

            var headers = state.GetProperty("axios").GetProperty("headers");

            return new TappyToonToken(
                headers.GetProperty("Authorization").GetString()!,
                headers.GetProperty("X-Device-Uuid").GetString()!);
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw new MnemaException("Failed to read the TappyToon token, the website may have changed", ex);
        }
    }

    private async Task<(string Session, string Device)> GetCookies(CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var settings = await unitOfWork.ProviderSettingsRepository.GetSettingsForProvider(Provider.TappyToon, cancellationToken);

        return (settings.GetKey(SessionCookie).Trim(), settings.GetKey(DeviceCookie));
    }

    private async Task SaveCookies(HttpResponseMessage response)
    {
        if (!response.Headers.TryGetValues(HeaderNames.SetCookie, out var headers)) return;

        // Values are url encoded, and have to be sent back the same way
        var cookies = SetCookieHeaderValue.ParseList(headers.ToList());
        var sessionCookie = cookies.LastOrDefault(c => c.Name == SessionCookieName)?.Value.Value;
        var deviceCookie = cookies.LastOrDefault(c => c.Name == DeviceCookieName)?.Value.Value;

        if (string.IsNullOrEmpty(sessionCookie) && string.IsNullOrEmpty(deviceCookie)) return;

        using var scope = scopeFactory.CreateScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var settings = await unitOfWork.ProviderSettingsRepository.GetSettingsForProvider(Provider.TappyToon, CancellationToken.None);

        if (!string.IsNullOrEmpty(sessionCookie)) settings.Settings.SetKey(SessionCookie, sessionCookie);
        if (!string.IsNullOrEmpty(deviceCookie)) settings.Settings.SetKey(DeviceCookie, deviceCookie);

        unitOfWork.ProviderSettingsRepository.Update(settings);
        await unitOfWork.CommitAsync(CancellationToken.None);
    }
}
