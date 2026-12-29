using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Mnema.Common;
using Mnema.Common.Exceptions;
using Mnema.Integrations.Kavita.Client;

namespace Mnema.Integrations.Kavita;

/// <summary>
/// Kavita could not be used. The message is meant for the user, and is shown as is
/// </summary>
/// <param name="isConnectionFailure">Kavita is unreachable, or rejected the connection itself (url or key), as opposed to a single request failing</param>
public class KavitaApiException(string message, Exception? inner = null, bool isConnectionFailure = false) : BadRequestException(message, inner)
{
    public bool IsConnectionFailure { get; } = isConnectionFailure;
}

internal sealed class KavitaApiClient : IKavitaApiClient
{
    private readonly KavitaClient _client;
    private readonly Func<string, Task>? _lockIntegration;

    public KavitaApiClient(HttpClient httpClient, string baseUrl, string apiKey, MetadataBag? metadata = null, Func<string, Task>? lockIntegration = null)
    {
        EnsureHttpUrl(baseUrl);

        httpClient.DefaultRequestHeaders.Add(Headers.KavitaAuthKey, apiKey);

        _client = new KavitaClient(httpClient, baseUrl.TrimEnd('/'));

        _lockIntegration = lockIntegration;
        AuthenticationAuthKey = apiKey;
        Metadata = metadata ?? new MetadataBag();
    }

    public string AuthenticationAuthKey { get; private init; }

    public MetadataBag Metadata { get; private init; }

    public async Task<ServerInfoSlimDto> TestConnectionAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var info = await _client.Server.GetServerInfoSlimAsync(cancellationToken);

            return info;
        }
        catch (ApiException ex)
        {
            throw Describe(ex);
        }
        catch (HttpRequestException ex)
        {
            throw new KavitaApiException("Could not reach Kavita, check the url", ex, isConnectionFailure: true);
        }
    }

    public async Task<IReadOnlyList<LibraryDto>> GetLibrariesAsync(CancellationToken cancellationToken = default)
    {
        return await Wrap(() => _client.Library.GetLibrariesAsync(cancellationToken)) ?? [];
    }

    private static SeriesFilterV2Dto SeriesFilter(IReadOnlyCollection<int> libraryIds, bool excludeCompleted)
    {
        var statements = new List<SeriesFilterStatementDto>
        {
            new() {
                Field = SeriesFilterField.Libraries,
                Comparison = FilterComparison.Contains,
                Value = string.Join(',', libraryIds)
            },
        };

        if (excludeCompleted)
        {
            statements.Add(new SeriesFilterStatementDto
            {
                Field = SeriesFilterField.PublicationStatus,
                Comparison = FilterComparison.NotEqual,
                Value = ((int)PublicationStatus.Completed).ToString(),
            });
        }

        return new SeriesFilterV2Dto { Combination = FilterCombination.And, Statements = statements };
    }

    private async Task<PagedList<SeriesDto>> GetSeriesAsync(IReadOnlyCollection<int> libraryIds, bool excludeCompleted = false,
        int page = 1, int pageSize = 100, CancellationToken cancellationToken = default)
    {
        var response = await Wrap(() => _client.Series.PostV2Async(page, pageSize, SeriesFilter(libraryIds, excludeCompleted), cancellationToken))
                       ?? throw new KavitaApiException("Kavita returned an empty series response");

        return new PagedList<SeriesDto>(response.Result, ReadTotalItems(response.Headers), page, pageSize);
    }

    private static int ReadTotalItems(IReadOnlyDictionary<string, IEnumerable<string>> headers)
    {
        var header = headers
            .FirstOrDefault(h => h.Key.Equals("Pagination", StringComparison.OrdinalIgnoreCase)).Value?.FirstOrDefault()
            ?? throw new KavitaApiException("Kavita did not return pagination information");

        using var json = JsonDocument.Parse(header);
        return json.RootElement.GetProperty("totalItems").GetInt32();
    }

    public async IAsyncEnumerable<PagedList<SeriesDto>> GetAllSeriesAsync(IReadOnlyCollection<int> libraryIds, bool excludeCompleted = false,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        const int pageSize = 100;

        for (var page = 1;; page++)
        {
            var batch = await GetSeriesAsync(libraryIds, excludeCompleted, page, pageSize, cancellationToken);
            if (!batch.Items.Any()) yield break;

            yield return batch;

            if (page >= batch.TotalPages) yield break;
        }
    }

    public Task<SeriesDto?> GetSeriesByIdAsync(int seriesId, CancellationToken cancellationToken = default)
    {
        return Wrap(() => _client.Series.GetBySeriesIdAsync(seriesId, cancellationToken));
    }

    public Task ScanFolderAsync(ScanFolderDto scanFolderDto, CancellationToken cancellationToken = default)
    {
        return Wrap(async () =>
        {
            await _client.Library.PostScanFolderAsync(scanFolderDto, cancellationToken);
            return true;
        });
    }

    private bool _locked;

    private async Task<T?> Wrap<T>(Func<Task<T>> request)
    {
        if (_locked) throw new KavitaApiException("The Kavita integration is locked after a connection failure. Release the lock on the integrations page to try again");

        try
        {
            return await request();
        }
        catch (ApiException ex) when (ex.StatusCode == 204)
        {
            // How ASP.NET sends null, the generated client only expects a 200
            return default;
        }
        catch (ApiException ex)
        {
            var described = Describe(ex);
            await LockIfUnusable(described);
            throw described;
        }
        catch (HttpRequestException ex)
        {
            var described = new KavitaApiException("Could not reach Kavita, check the url", ex, isConnectionFailure: true);
            await LockIfUnusable(described);
            throw described;
        }
    }

    private async Task LockIfUnusable(KavitaApiException exception)
    {
        if (!exception.IsConnectionFailure || _lockIntegration == null) return;

        _locked = true;
        await _lockIntegration(exception.Message);
    }

    private static KavitaApiException Describe(ApiException ex)
    {
        var message = ex.StatusCode switch
        {
            401 or 403 => "Kavita rejected the API key",
            404 => "Kavita was not found at this url",
            >= 200 and < 300 => "Kavita sent a response Mnema does not understand",
            _ => $"Kavita responded with status {ex.StatusCode}",
        };

        var isConnectionFailure = ex.StatusCode is 401 or 403 or 404 or >= 500;
        return new KavitaApiException(message, ex, isConnectionFailure);
    }

    private static void EnsureHttpUrl(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
        {
            throw new KavitaApiException("The Kavita url must start with http:// or https://");
        }
    }
}
