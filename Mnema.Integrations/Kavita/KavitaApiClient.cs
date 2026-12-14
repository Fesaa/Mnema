using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Kiota.Abstractions;
using Microsoft.Kiota.Abstractions.Authentication;
using Microsoft.Kiota.Http.HttpClientLibrary;
using Microsoft.Kiota.Http.HttpClientLibrary.Middleware;
using Microsoft.Kiota.Http.HttpClientLibrary.Middleware.Options;
using Mnema.Common;
using Mnema.Common.Exceptions;
using Mnema.Integrations.Kavita.Client;
using Mnema.Integrations.Kavita.Client.Models;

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
    // Values of Kavita's SeriesFilterField, FilterComparison and FilterCombination enums
    private const int FieldPublicationStatus = 2;
    private const int FieldLibraries = 19;
    private const int ComparisonContains = 5;
    private const int ComparisonNotEqual = 9;
    private const int CombinationAnd = 1;

    private readonly KavitaClient _client;
    private readonly Func<Task>? _lockIntegration;

    public KavitaApiClient(HttpClient httpClient, string baseUrl, string apiKey, MetadataBag? metadata = null, Func<Task>? lockIntegration = null)
    {
        EnsureHttpUrl(baseUrl);

        var auth = new HeaderAuthenticationProvider(Headers.KavitaAuthKey, apiKey);

        _client = new KavitaClient(new HttpClientRequestAdapter(auth, httpClient: httpClient)
        {
            BaseUrl = baseUrl.TrimEnd('/'),
        });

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
            var info = await _client.Api.Server.ServerInfoSlim.GetAsync(cancellationToken: cancellationToken)
                       ?? throw new KavitaApiException("Kavita returned an empty server info response");

            // server-info-slim is anonymous, so also hit an endpoint that requires a valid key
            await _client.Api.Account.GetAsync(cancellationToken: cancellationToken);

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
        return await Wrap(() => _client.Api.Library.Libraries.GetAsync(cancellationToken: cancellationToken)) ?? [];
    }

    private static SeriesFilterV2Dto SeriesFilter(IReadOnlyCollection<int> libraryIds, bool excludeCompleted)
    {
        var statements = new List<SeriesFilterStatementDto>
        {
            new() { Field = FieldLibraries, Comparison = ComparisonContains, Value = string.Join(',', libraryIds) },
        };

        if (excludeCompleted)
        {
            statements.Add(new SeriesFilterStatementDto
            {
                Field = FieldPublicationStatus,
                Comparison = ComparisonNotEqual,
                Value = ((int)KavitaPublicationStatus.Completed).ToString(),
            });
        }

        return new SeriesFilterV2Dto { Combination = CombinationAnd, Statements = statements };
    }

    private async Task<PagedList<SeriesDto>> GetSeriesAsync(IReadOnlyCollection<int> libraryIds, bool excludeCompleted = false,
        int page = 1, int pageSize = 100, CancellationToken cancellationToken = default)
    {
        var inspection = new HeadersInspectionHandlerOption { InspectResponseHeaders = true };

        var series = await Wrap(() => _client.Api.Series.V2.PostAsync(SeriesFilter(libraryIds, excludeCompleted), config =>
        {
            config.QueryParameters.PageNumber = page;
            config.QueryParameters.PageSize = pageSize;
            config.Options.Add(inspection);
        }, cancellationToken)) ?? [];

        return new PagedList<SeriesDto>(series, ReadTotalItems(inspection), page, pageSize);
    }

    private static int ReadTotalItems(HeadersInspectionHandlerOption inspection)
    {
        var header = inspection.ResponseHeaders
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
        return Wrap(() => _client.Api.Series[seriesId].GetAsync(cancellationToken: cancellationToken));
    }

    public Task<SeriesMetadataDto?> GetSeriesMetadataAsync(int seriesId,
        CancellationToken cancellationToken = default)
    {
        return Wrap(() => _client.Api.Series.Metadata.GetAsync(
            config => config.QueryParameters.SeriesId = seriesId, cancellationToken));
    }

    public Task<Stream?> GetSeriesCoverAsync(int seriesId, CancellationToken cancellationToken = default)
    {
        return Wrap(() => _client.Api.Image.SeriesCover.GetAsync(
            config => config.QueryParameters.SeriesId = seriesId, cancellationToken));
    }

    public Task ScanFolderAsync(ScanFolderDto scanFolderDto, CancellationToken cancellationToken = default)
    {
        return Wrap(() => _client.Api.Library.ScanFolder.PostAsync(scanFolderDto, cancellationToken: cancellationToken));
    }

    private bool _locked;

    private async Task<T> Wrap<T>(Func<Task<T>> request)
    {
        if (_locked) throw new KavitaApiException("The Kavita integration is locked after a connection failure. Release the lock on the integrations page to try again");

        try
        {
            return await request();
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
        await _lockIntegration();
    }

    private static KavitaApiException Describe(ApiException ex)
    {
        var message = ex.ResponseStatusCode switch
        {
            401 or 403 => "Kavita rejected the API key",
            404 => "Kavita was not found at this url",
            _ => $"Kavita responded with status {ex.ResponseStatusCode}",
        };

        var isConnectionFailure = ex.ResponseStatusCode is 401 or 403 or 404 or >= 500;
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
