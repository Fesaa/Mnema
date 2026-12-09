using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Kiota.Abstractions;
using Microsoft.Kiota.Abstractions.Authentication;
using Microsoft.Kiota.Http.HttpClientLibrary;
using Mnema.Common;
using Mnema.Common.Exceptions;
using Mnema.Integrations.Kavita.Client;
using Mnema.Integrations.Kavita.Client.Models;

namespace Mnema.Integrations.Kavita;

/// <summary>
/// Kavita could not be used. The message is meant for the user, and is shown as is
/// </summary>
public class KavitaApiException(string message, Exception? inner = null) : BadRequestException(message, inner);

internal sealed class KavitaApiClient : IKavitaApiClient
{
    // Values of Kavita's SeriesFilterField, FilterComparison and FilterCombination enums
    private const int FieldPublicationStatus = 2;
    private const int FieldLibraries = 19;
    private const int ComparisonEqual = 0;
    private const int ComparisonNotEqual = 9;
    private const int CombinationAnd = 1;

    private readonly KavitaClient _client;

    public KavitaApiClient(HttpClient httpClient, string baseUrl, string apiKey, MetadataBag? metadata = null)
    {
        EnsureHttpUrl(baseUrl);

        var auth = new HeaderAuthenticationProvider(Headers.KavitaAuthKey, apiKey);

        _client = new KavitaClient(new HttpClientRequestAdapter(auth, httpClient: httpClient)
        {
            BaseUrl = baseUrl.TrimEnd('/'),
        });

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
            throw new KavitaApiException("Could not reach Kavita, check the url", ex);
        }
    }

    public async Task<IReadOnlyList<LibraryDto>> GetLibrariesAsync(CancellationToken cancellationToken = default)
    {
        return await Wrap(() => _client.Api.Library.Libraries.GetAsync(cancellationToken: cancellationToken)) ?? [];
    }

    public async Task<IReadOnlyList<SeriesDto>> GetSeriesAsync(int libraryId, bool excludeCompleted = false,
        int page = 1, int pageSize = 100, CancellationToken cancellationToken = default)
    {
        var statements = new List<SeriesFilterStatementDto>
        {
            new() { Field = FieldLibraries, Comparison = ComparisonEqual, Value = libraryId.ToString() },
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

        var filter = new SeriesFilterV2Dto { Combination = CombinationAnd, Statements = statements };

        var series = await Wrap(() => _client.Api.Series.V2.PostAsync(filter, config =>
        {
            config.QueryParameters.PageNumber = page;
            config.QueryParameters.PageSize = pageSize;
        }, cancellationToken));

        return series ?? [];
    }

    public async IAsyncEnumerable<SeriesDto> GetAllSeriesAsync(int libraryId, bool excludeCompleted = false,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        const int pageSize = 100;

        for (var page = 1;; page++)
        {
            var batch = await GetSeriesAsync(libraryId, excludeCompleted, page, pageSize, cancellationToken);
            foreach (var series in batch)
            {
                yield return series;
            }

            if (batch.Count < pageSize) yield break;
        }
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

    private static async Task<T> Wrap<T>(Func<Task<T>> request)
    {
        try
        {
            return await request();
        }
        catch (ApiException ex)
        {
            throw Describe(ex);
        }
        catch (HttpRequestException ex)
        {
            throw new KavitaApiException("Could not reach Kavita, check the url", ex);
        }
    }

    private static KavitaApiException Describe(ApiException ex)
    {
        var message = ex.ResponseStatusCode switch
        {
            401 or 403 => "Kavita rejected the API key",
            404 => "Kavita was not found at this url",
            _ => $"Kavita responded with status {ex.ResponseStatusCode}",
        };

        return new KavitaApiException(message, ex);
    }

    private static void EnsureHttpUrl(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
        {
            throw new KavitaApiException("The Kavita url must start with http:// or https://");
        }
    }
}
