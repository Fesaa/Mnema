using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Mnema.Common.Exceptions;

namespace Mnema.Integrations.QBittorrent;

internal sealed class QBitClient : IQBitClient
{
    private static readonly Version StartStopApiVersion = new(2, 11, 0);

    private readonly HttpClient _client;
    private readonly Func<string, Task>? _lockIntegration;
    private Version? _webApiVersion;

    public QBitClient(HttpClient client, string baseUrl, string apiKey, Func<string, Task>? lockIntegration = null)
    {
        _lockIntegration = lockIntegration;
        _client = client;
        _client.BaseAddress = new Uri(baseUrl.TrimEnd('/') + "/");
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
    }

    public bool IsLocked { get; private set; }

    public async Task<Version> GetWebApiVersionAsync(CancellationToken token = default)
    {
        if (_webApiVersion != null) return _webApiVersion;

        var body = await SendAsync(HttpMethod.Get, "api/v2/app/webapiVersion", null, token);
        _webApiVersion = Version.TryParse(body.Trim(), out var version) ? version : new Version(2, 0, 0);
        return _webApiVersion;
    }

    public Task<IReadOnlyList<TorrentInfo>> GetTorrentsAsync(TorrentListQuery? query = null, CancellationToken token = default)
    {
        return ExecuteAsync(async () =>
        {
            var body = await SendAsync(HttpMethod.Get, await BuildTorrentListUriAsync(query, token), null, token);
            var torrents = JsonSerializer.Deserialize<List<TorrentInfo>>(body) ?? [];

            IReadOnlyList<TorrentInfo> result = torrents;
            return result;
        });
    }

    public async Task AddTorrentsAsync(AddTorrentUrlsRequest request, CancellationToken token = default)
    {
        await ExecuteAsync(async () =>
        {
            var parameters = new Dictionary<string, string>
            {
                ["urls"] = string.Join("\n", request.TorrentUrls.Select(url => url.AbsoluteUri)),
            };

            if (!string.IsNullOrEmpty(request.DownloadFolder))
            {
                parameters["savepath"] = request.DownloadFolder;
            }

            if (!string.IsNullOrEmpty(request.Category))
            {
                parameters["category"] = request.Category;
            }

            if (request.Tags != null)
            {
                parameters["tags"] = string.Join(",", request.Tags);
            }

            parameters["paused"] = request.Paused ? "true" : "false";
            parameters["stopped"] = request.Paused ? "true" : "false";

            string body;
            try
            {
                body = await SendAsync(HttpMethod.Post, "api/v2/torrents/add", parameters, token);
            }
            catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.Conflict)
            {
                throw new BadRequestException("qBittorrent refused to add the torrent. It may already be present, or the integration rejected it.");
            }

            ThrowIfAddFailed(body);
        });
    }

    private static void ThrowIfAddFailed(string body)
    {
        var trimmed = body.Trim();
        if (trimmed.Equals("Fails.", StringComparison.OrdinalIgnoreCase))
        {
            throw new BadRequestException("qBittorrent failed to add the torrent");
        }

        // 4.X
        if (trimmed.Length == 0 || trimmed.Equals("Ok.", StringComparison.OrdinalIgnoreCase)) return;

        // 5.X
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(trimmed);
        }
        catch (JsonException)
        {
            return;
        }

        using (document)
        {
            if (document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("failure_count", out var failureCount)
                && failureCount.TryGetInt32(out var failures)
                && failures > 0)
            {
                throw new BadRequestException("qBittorrent failed to add the torrent");
            }
        }
    }

    public async Task DeleteTorrentsAsync(IEnumerable<string> hashes, bool deleteFiles, CancellationToken token = default)
    {
        await ExecuteAsync(async () =>
        {
            var parameters = new Dictionary<string, string>
            {
                ["hashes"] = string.Join("|", hashes),
                ["deleteFiles"] = deleteFiles ? "true" : "false",
            };

            await SendAsync(HttpMethod.Post, "api/v2/torrents/delete", parameters, token);
        });
    }

    public Task<IReadOnlyList<TorrentContent>> GetTorrentContentsAsync(string hash, CancellationToken token = default)
    {
        return ExecuteAsync(async () =>
        {
            string body;
            try
            {
                body = await SendAsync(HttpMethod.Get, $"api/v2/torrents/files?hash={Uri.EscapeDataString(hash)}", null, token);
            }
            catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
            {
                // Torrents are added in the background, qBittorrent doesn't know the hash until it has the .torrent file
                return [];
            }

            var contents = JsonSerializer.Deserialize<List<TorrentContent>>(body) ?? [];

            IReadOnlyList<TorrentContent> result = contents;
            return result;
        });
    }

    public async Task SetFilePriorityAsync(string hash, IEnumerable<int> indices, TorrentContentPriority priority, CancellationToken token = default)
    {
        await ExecuteAsync(async () =>
        {
            var parameters = new Dictionary<string, string>
            {
                ["hash"] = hash,
                ["id"] = string.Join("|", indices),
                ["priority"] = ((int)priority).ToString(),
            };

            await SendAsync(HttpMethod.Post, "api/v2/torrents/filePrio", parameters, token);
        });
    }

    public async Task ResumeTorrentsAsync(IEnumerable<string> hashes, CancellationToken token = default)
    {
        await ExecuteAsync(async () =>
        {
            var parameters = new Dictionary<string, string>
            {
                ["hashes"] = string.Join("|", hashes),
            };

            var endpoint = await GetWebApiVersionAsync(token) >= StartStopApiVersion
                ? "api/v2/torrents/start"
                : "api/v2/torrents/resume";

            await SendAsync(HttpMethod.Post, endpoint, parameters, token);
        });
    }

    private async Task<T> ExecuteAsync<T>(Func<Task<T>> action)
    {
        if (IsLocked) throw new MnemaException("The qBittorrent integration is locked after a connection failure. Release the lock on the integrations page to try again");

        try
        {
            return await action();
        }
        catch (HttpRequestException ex) when (ex.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            throw await Lock("qBittorrent rejected the API key. Check the key, and that qBittorrent is version 5.2.0 or newer.", ex);
        }
        catch (HttpRequestException ex) when (ex.StatusCode is null or >= HttpStatusCode.InternalServerError)
        {
            throw await Lock("Could not reach qBittorrent, check the url", ex);
        }
    }

    private async Task<MnemaException> Lock(string message, Exception inner)
    {
        var exception = new MnemaException(message, inner);
        if (_lockIntegration == null) return exception;

        IsLocked = true;
        await _lockIntegration(exception.Message);
        return exception;
    }

    private async Task ExecuteAsync(Func<Task> action)
    {
        await ExecuteAsync(async () =>
        {
            await action();
            return true;
        });
    }

    private async Task<string> SendAsync(
        HttpMethod method,
        string requestUri,
        IDictionary<string, string>? parameters,
        CancellationToken token)
    {
        using var request = new HttpRequestMessage(method, requestUri);
        if (parameters != null)
        {
            request.Content = new FormUrlEncodedContent(parameters);
        }

        using var response = await _client.SendAsync(request, token);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync(token);
    }

    private async Task<string> BuildTorrentListUriAsync(TorrentListQuery? query, CancellationToken token)
    {
        if (query == null) return "api/v2/torrents/info";

        var webApiVersion = await GetWebApiVersionAsync(token);

        var parameters = new Dictionary<string, string>();

        if (query.Filter != TorrentListFilter.All)
        {
            parameters["filter"] = query.Filter switch
            {
                TorrentListFilter.Paused => webApiVersion >= StartStopApiVersion ? "stopped" : "paused",
                TorrentListFilter.Resumed => webApiVersion >= StartStopApiVersion ? "running" : "resumed",
                TorrentListFilter.StalledUploading => "stalled_uploading",
                TorrentListFilter.StalledDownloading => "stalled_downloading",
                _ => query.Filter.ToString().ToLowerInvariant(),
            };
        }

        if (query.Category != null)
        {
            parameters["category"] = query.Category;
        }

        if (query.SortBy != null)
        {
            parameters["sort"] = query.SortBy;
        }

        if (query.ReverseSort)
        {
            parameters["reverse"] = "true";
        }

        if (query.Limit.HasValue)
        {
            parameters["limit"] = query.Limit.Value.ToString();
        }

        if (query.Offset.HasValue)
        {
            parameters["offset"] = query.Offset.Value.ToString();
        }

        if (query.Hashes != null)
        {
            parameters["hashes"] = string.Join("|", query.Hashes);
        }

        if (query.Tag != null)
        {
            parameters["tag"] = query.Tag;
        }

        var queryString = string.Join("&",
            parameters.Select(p => $"{Uri.EscapeDataString(p.Key)}={Uri.EscapeDataString(p.Value)}"));

        return queryString.Length == 0
            ? "api/v2/torrents/info"
            : $"api/v2/torrents/info?{queryString}";
    }

    public void Dispose()
    {
        _client.Dispose();
    }
}
