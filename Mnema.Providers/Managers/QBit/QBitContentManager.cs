using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Linq;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;
using Hangfire;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Mnema.API.Content.Downloads;
using Mnema.API.Content.Releases;
using Mnema.API.Data;
using Mnema.API.Notifications;
using Mnema.API.Settings;
using Mnema.Common;
using Mnema.Common.Exceptions;
using Mnema.Integrations.QBittorrent;
using Mnema.Models.DTOs;
using Mnema.Models.DTOs.Content;
using Mnema.Models.DTOs.UI;
using Mnema.Models.Enums;
using Mnema.Models.Internal;

namespace Mnema.Providers.Managers.QBit;

internal partial class QBitContentManager(
    ILogger<QBitContentManager> logger,
    ApplicationConfiguration configuration,
    IServiceScopeFactory scopeFactory,
    IQBitClientFactory qBitClientFactory,
    IAcquisitionTracker acquisitionTracker)
    : IContentManager, IConfigurationProvider, IContentFileManager, IDisposable
{
    private const string MnemaCategory = "Mnema";
    private const string CancelledReason = "Cancelled before the download finished";
    private static readonly Version ApiKeyMinimumWebApiVersion = new(2, 14, 1);

    private readonly SemaphoreSlim _clientLock = new(1, 1);
    private IQBitClient? _client;

    private static readonly List<Provider> SupportedProviders = [Provider.Nyaa];

    public async Task Download(DownloadRequestDto request)
    {
        if (!SupportedProviders.Contains(request.Provider))
            throw new MnemaException($"Provider {request.Provider} is not supported");

        if (string.IsNullOrEmpty(request.DownloadUrl))
            throw new MnemaException($"Download url is missing");

        using var scope = scopeFactory.CreateScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        if (await HasDuplicateDownloadAsync(unitOfWork, request))
        {
            if (request.GetKey(RequestConstants.IsGroupedDownload))
            {
                var hardcoverId = request.GetKey(RequestConstants.HardcoverSeriesIdKey);
                var mangaBakaId = request.GetKey(RequestConstants.MangaBakaKey);

                throw new BadRequestException($"A download for Hardcover({hardcoverId}) or MangaBaka({mangaBakaId}) is already being downloaded. Cannot queue the same series");
            }

            throw new MnemaException($"Torrent with hash {request.Id} has already been added");
        }

        BackgroundJob.Enqueue((Expression<Func<Task>>)(() => DownloadTorrent(request, CancellationToken.None)));
    }

    internal static async Task<bool> HasDuplicateDownloadAsync(IUnitOfWork unitOfWork, DownloadRequestDto request, CancellationToken ct = default)
    {
        if (!request.GetKey(RequestConstants.IsGroupedDownload))
            return await unitOfWork.ExternalDownloadRepository.ExistsByExternalId(request.Id, ct);

        var hardcoverId = request.GetKey(RequestConstants.HardcoverSeriesIdKey);
        var mangaBakaId = request.GetKey(RequestConstants.MangaBakaKey);

        if (string.IsNullOrEmpty(hardcoverId) && string.IsNullOrEmpty(mangaBakaId))
        {
            throw new BadRequestException("Grouped downloads must contain external metadata");
        }

        var externalDownloads = await unitOfWork.ExternalDownloadRepository.GetByExternalId(request.Id, ct);

        return externalDownloads.Any(ed =>
        {
            var edHardcoverId = ed.GetKey(RequestConstants.HardcoverSeriesIdKey);
            var edMangaBakaId = ed.GetKey(RequestConstants.MangaBakaKey);

            return (!string.IsNullOrEmpty(edHardcoverId) && edHardcoverId == hardcoverId)
                || (!string.IsNullOrEmpty(edMangaBakaId) && edMangaBakaId == mangaBakaId);
        });
    }

    public async Task StopDownload(StopRequestDto request)
    {
        if (!SupportedProviders.Contains(request.Provider))
            throw new MnemaException($"Provider {request.Provider} is not supported");

        using var scope = scopeFactory.CreateScope();
        var messageService = scope.ServiceProvider.GetRequiredService<IMessageService>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        var externalDownload = await GetExternalDownload(request.Id, CancellationToken.None);

        if (!request.DeleteFromDownloadClient)
        {
            await unitOfWork.ExternalDownloadRepository.DeleteById(externalDownload.Id);
            await acquisitionTracker.Cancelled(ToTarget(externalDownload), CancelledReason);
            await messageService.DeleteContent(request.Id);
            return;
        }

        var allDownloads = await unitOfWork.ExternalDownloadRepository.GetByExternalId(externalDownload.ExternalId);

        if (allDownloads.Count > 1)
        {
            logger.LogDebug("More than one external download found for hash {Hash}, stopping download of files instead", externalDownload.ExternalId);

            await FilterContent(externalDownload.ExternalId, currentlySelected => currentlySelected
                .Except(externalDownload.Files.Select(f => f.FullPath))
                .ToList(), ct: CancellationToken.None);
        }
        else
        {
            await (await GetClient()).DeleteTorrentsAsync([externalDownload.ExternalId], true);
        }

        await unitOfWork.ExternalDownloadRepository.DeleteById(externalDownload.Id);
        await acquisitionTracker.Cancelled(ToTarget(externalDownload), CancelledReason);
        await messageService.DeleteContent(request.Id);
    }

    public async Task<bool> HasContent(Provider provider, string id)
    {
        if (!SupportedProviders.Contains(provider))
            throw new MnemaException($"Provider {provider} is not supported");

        var scope = scopeFactory.CreateScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        return await unitOfWork.ExternalDownloadRepository.ExistsByExternalId(id);
    }

    public async Task<IEnumerable<IContent>> GetAllContent(Provider provider)
    {
        if (!SupportedProviders.Contains(provider))
            throw new MnemaException($"Provider {provider} is not supported");

        using var scope = scopeFactory.CreateScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        var torrents = await GetTorrents(provider);
        if (torrents.Count == 0) return [];

        List<IContent> contents = [];

        var externalDownloads = await unitOfWork.ExternalDownloadRepository.GetAll(CancellationToken.None);
        foreach (var externalDownload in externalDownloads)
        {
            var torrent = torrents.FirstOrDefault(t => t.Hash.Equals(externalDownload.ExternalId, StringComparison.OrdinalIgnoreCase));
            if (torrent == null)
            {
                logger.LogWarning("External download has no linked torrent: {Id}", externalDownload.Id);
                continue;
            }

            contents.Add(new ExternalDownloadContent(externalDownload, torrent));
        }

        return contents;
    }

    private readonly ConcurrentDictionary<Provider, (IReadOnlyList<TorrentInfo> Torrents, DateTime CachedAt)> _torrents = new();
    private static readonly TimeSpan CacheDuration = TimeSpan.FromSeconds(15);

    private async Task<IReadOnlyList<TorrentInfo>> GetTorrents(Provider provider)
    {
        if (_torrents.TryGetValue(provider, out var cached) &&
            DateTime.UtcNow - cached.CachedAt < CacheDuration)
        {
            return cached.Torrents;
        }

        IReadOnlyList<TorrentInfo> torrents;
        try
        {
            torrents = await (await GetClient()).GetTorrentsAsync(new TorrentListQuery
            {
                Category = MnemaCategory,
                Tag = provider.ToString(),
            });
        }
        catch (MnemaException ex)
        {
            logger.LogTrace(ex, "Failed to load torrent list");
            return [];
        }

        _torrents[provider] = (torrents, DateTime.UtcNow);
        return torrents;
    }

    public Task<List<FormFieldDefinition>> GetFormControls(CancellationToken cancellationToken)
    {
        return Task.FromResult<List<FormFieldDefinition>>([
            new TextFieldDefinition
            {
                Key = QBitConfiguration.UrlKey.Key,
                Validators = new FormValidatorsBuilder()
                    .WithIsUrl()
                    .WithRequired()
                    .Build()
            },
            new TextFieldDefinition
            {
                Key = QBitConfiguration.ApiKey.Key,
                Validators = FormValidatorsBuilder.Required
            },
        ]);
    }

    public async Task<ConfigurationValidationResponseDto> ValidateConfiguration(MetadataBag metadata, CancellationToken cancellationToken)
    {
        using var client = qBitClientFactory.Create(metadata);
        if (client is null) return new ConfigurationValidationResponseDto(false, "Missing url or API key");

        try
        {
            var version = await client.GetWebApiVersionAsync(cancellationToken);
            if (version < ApiKeyMinimumWebApiVersion)
            {
                return new ConfigurationValidationResponseDto(false,
                    $"API keys require qBittorrent 5.2.0 or newer (WebAPI {ApiKeyMinimumWebApiVersion}), found WebAPI {version}");
            }

            return new ConfigurationValidationResponseDto(true);
        }
        catch (HttpRequestException ex) when (ex.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            return new ConfigurationValidationResponseDto(false,
                "qBittorrent rejected the API key. Check the key, and that qBittorrent is version 5.2.0 or newer");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to validate qBittorrent configuration");
            return new ConfigurationValidationResponseDto(false, ex.Message);
        }
    }

    public async Task ReloadConfiguration(CancellationToken cancellationToken)
    {
        await InvalidateClient();
    }

    public void Dispose()
    {
        _client?.Dispose();
        _clientLock.Dispose();
    }

    private async Task InvalidateClient()
    {
        await _clientLock.WaitAsync();
        try
        {
            _client?.Dispose();
            _client = null;
        }
        finally
        {
            _clientLock.Release();
        }
    }

    private async Task<IQBitClient> GetClient()
    {
        if (_client is { IsLocked: false }) return _client;

        await _clientLock.WaitAsync();
        try
        {
            if (_client is { IsLocked: false }) return _client;

            _client?.Dispose();
            _client = null;

            return _client = await qBitClientFactory.Create() ?? throw new MnemaException("qBittorrent client is not available.");
        }
        finally
        {
            _clientLock.Release();
        }
    }
}
