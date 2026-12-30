using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO.Abstractions;
using System.Linq;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Mnema.API.Connections;
using Mnema.API.Content.Publication;
using Mnema.API.Content.Releases;
using Mnema.API.Metrics;
using Mnema.API.Notifications;
using Mnema.API.Settings;
using Mnema.Common.Exceptions;
using Mnema.Common.Metrics;
using Mnema.Models.DTOs.Content;
using Mnema.Models.Enums;
using Mnema.Models.Internal;

namespace Mnema.Providers.Managers.Publication;

internal partial class PublicationManager : IPublicationManager, IAsyncDisposable
{
    private readonly IAcquisitionTracker _acquisitionTracker;
    private readonly ApplicationConfiguration _configuration;
    private readonly DownloadMetrics _downloadMetrics;

    private readonly ConcurrentDictionary<string, IPublication> _content = new();

    private readonly CancellationTokenSource _cts = new();
    private readonly Channel<IPublication> _downloadingChannel;
    private readonly IFileSystem _fileSystem;
    private readonly Channel<IPublication> _loadingChannel;
    private readonly ILogger<PublicationManager> _logger;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly Task _workerTask;

    public PublicationManager(
        ILogger<PublicationManager> logger,
        IServiceScopeFactory scopeFactory,
        IFileSystem fileSystem,
        ApplicationConfiguration configuration,
        DownloadMetrics downloadMetrics,
        IAcquisitionTracker acquisitionTracker
    )
    {
        _logger = logger;
        _fileSystem = fileSystem;
        _scopeFactory = scopeFactory;
        _configuration = configuration;
        _downloadMetrics = downloadMetrics;
        _acquisitionTracker = acquisitionTracker;

        var channelOptions = new BoundedChannelOptions(100)
        {
            FullMode = BoundedChannelFullMode.Wait
        };

        _loadingChannel = Channel.CreateBounded<IPublication>(channelOptions);
        _downloadingChannel = Channel.CreateBounded<IPublication>(channelOptions);

        _workerTask = Task.Run(WorkerAsync);

        _logger.LogTrace("PublicationManager initialized");
    }

    public async ValueTask DisposeAsync()
    {
        _logger.LogTrace("Shutting down PublicationManager");

        await _cts.CancelAsync();

        _loadingChannel.Writer.Complete();
        _downloadingChannel.Writer.Complete();

        var timeoutTask = Task.Delay(TimeSpan.FromSeconds(30));
        var completedTask = await Task.WhenAny(_workerTask, timeoutTask);

        if (completedTask == timeoutTask)
            _logger.LogWarning("PublicationManager shutdown timeout");
        else
            _logger.LogTrace("PublicationManager shutdown complete");

        _cts.Dispose();
    }

    public async Task Download(DownloadRequestDto request)
    {
        using var scope = _scopeFactory.CreateScope();
        var messageService = scope.ServiceProvider.GetRequiredService<IMessageService>();

        if (_content.ContainsKey(request.Id)) throw new MnemaException("errors.downloads.already-exists");

        var publication = await CreatePublication(request);

        if (!_content.TryAdd(publication.Id, publication)) throw new MnemaException("errors.downloads.add-failed");

        await messageService.AddContent(publication.DownloadInfo);

        try
        {
            await AddToLoadingQueueAsync(publication);
        }
        catch
        {
            await publication.DisposeAsync();
            _content.TryRemove(publication.Id, out _);
            await messageService.DeleteContent(publication.Id);
            throw;
        }
    }

    public async Task StopDownload(StopRequestDto request)
    {
        if (!_content.TryRemove(request.Id, out var publication)) throw new NotFoundException();

        if (publication.State != ContentState.Cancel)
            _logger.LogInformation("Removing content: {Id} - {Title}, SavingFiles: {DeleteFiles}",
                publication.Id, publication.Title, !request.DeleteFiles);

        await publication.Cancel();

        _ = Task.Run((Func<Task?>)(() => CleanupAfterDownload(publication, request.DeleteFiles)));
    }

    public async Task MoveToDownloadQueue(string id)
    {
        if (!_content.TryGetValue(id, out var publication)) throw new MnemaException("errors.downloads.not-found");

        await AddToDownloadQueueAsync(publication);
    }

    public Task<bool> HasContent(Provider provider, string id)
    {
        return Task.FromResult(_content.ContainsKey(id));
    }

    public Task<IEnumerable<IContent>> GetAllContent(Provider provider)
    {
        return Task.FromResult<IEnumerable<IContent>>(_content.Values.ToList());
    }

    public Task<MessageDto> RelayMessage(MessageDto message, CancellationToken ct = default)
    {
        if (!_content.TryGetValue(message.ContentId, out var publication)) throw new NotFoundException();

        return publication.ProcessMessage(message);
    }

    public Task<IPublication?> GetPublicationById(string id)
    {
        if (!_content.TryGetValue(id, out var publication)) return Task.FromResult<IPublication?>(null);

        return Task.FromResult<IPublication?>(publication);
    }

    private async Task AddToLoadingQueueAsync(IPublication publication)
    {
        try
        {
            await _loadingChannel.Writer.WriteAsync(publication, _cts.Token);
        }
        catch (OperationCanceledException)
        {
            throw new InvalidOperationException("Queue is shutting down");
        }
        catch (ChannelClosedException)
        {
            throw new InvalidOperationException("Queue is closed");
        }
    }

    private async Task AddToDownloadQueueAsync(IPublication publication)
    {
        try
        {
            await _downloadingChannel.Writer.WriteAsync(publication, _cts.Token);
        }
        catch (OperationCanceledException)
        {
            throw new InvalidOperationException("Queue is shutting down");
        }
        catch (ChannelClosedException)
        {
            throw new InvalidOperationException("Queue is closed");
        }
    }

    /// <summary>
    ///     Worker that prioritizes loading queue over download queue
    ///     Matches the Go implementation's select statement behavior
    /// </summary>
    private async Task WorkerAsync()
    {
        _logger.LogTrace("Worker started");

        try
        {
            while (!_cts.Token.IsCancellationRequested)
            {
                if (_loadingChannel.Reader.TryRead(out var loadingContent))
                {
                    await ProcessLoadInfoAsync(loadingContent);
                    continue;
                }

                if (_downloadingChannel.Reader.TryRead(out var downloadingContent))
                {
                    await ProcessDownloadInfoAsync(downloadingContent);
                    continue;
                }

                var loadingTask = _loadingChannel.Reader.WaitToReadAsync(_cts.Token).AsTask();
                var downloadingTask = _downloadingChannel.Reader.WaitToReadAsync(_cts.Token).AsTask();

                var completedTask = await Task.WhenAny(loadingTask, downloadingTask);

                if (completedTask == loadingTask)
                {
                    var content = await _loadingChannel.Reader.ReadAsync();
                    await ProcessLoadInfoAsync(content);
                }
                else
                {
                    var content = await _downloadingChannel.Reader.ReadAsync();
                    await ProcessDownloadInfoAsync(content);
                }
            }
        }
        catch (OperationCanceledException)
        {
            _logger.LogTrace("Worker cancelled");
        }
        catch (ChannelClosedException)
        {
            _logger.LogTrace("Channel closed");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Worker encountered an error");
        }
        finally
        {
            _logger.LogTrace("Worker stopped");
        }
    }

    /// <summary>
    ///     Processes loading metadata for a publication
    ///     If ready, moves to download queue automatically
    /// </summary>
    private async Task ProcessLoadInfoAsync(IPublication publication)
    {
        if (IsStopped(publication)) return;

        var started = Stopwatch.GetTimestamp();

        try
        {
            _logger.LogTrace("Starting load info for {Id} - {Title}", publication.Id, publication.Title);

            await publication.LoadMetadataAsync(CancellationTokenSource.CreateLinkedTokenSource(_cts.Token));

            _downloadMetrics.RecordMetadataLoad(publication.Request.Provider,
                publication.State == ContentState.Cancel ? MnemaMetrics.Failed : MnemaMetrics.Success,
                Stopwatch.GetElapsedTime(started));

            if (publication.State == ContentState.Ready)
            {
                _logger.LogTrace("Content {Id} is ready after loading, moving to download queue", publication.Id);
                await AddToDownloadQueueAsync(publication);
            }
        }
        catch (Exception ex)
        {
            _downloadMetrics.RecordMetadataLoad(publication.Request.Provider, MnemaMetrics.OutcomeOf(ex),
                Stopwatch.GetElapsedTime(started));

            if (IsStopped(publication))
            {
                _logger.LogTrace("{Id} - {Title} was stopped while loading", publication.Id, publication.Title);
                return;
            }

            _logger.LogError(ex, "Unhandled exceptions while loading metadata {Title}", publication.Title);
            SetFailureReason(publication, ex);

            await StopFailedDownload(publication);
        }
    }

    private async Task ProcessDownloadInfoAsync(IPublication publication)
    {
        // Stopped while it was still in the queue
        if (IsStopped(publication)) return;

        try
        {
            _logger.LogTrace("Starting download for {Id} - {Title}", publication.Id, publication.Title);

            await publication.DownloadContentAsync(CancellationTokenSource.CreateLinkedTokenSource(_cts.Token));
        }
        catch (OperationCanceledException)
        {
            _logger.LogTrace("Download for {Id} - {Title} was caught in a cancel", publication.Id, publication.Title);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unhandled exceptions while downloading {Title}", publication.Title);
            SetFailureReason(publication, ex);

            using var scope = _scopeFactory.CreateScope();
            var externalConnectionService = scope.ServiceProvider.GetRequiredService<IConnectionService>();
            externalConnectionService.CommunicateDownloadFailure(publication.DownloadInfo, ex);

            await StopFailedDownload(publication);
        }
    }

    private bool IsStopped(IPublication publication) => !_content.Values.Contains(publication);

    private async Task StopFailedDownload(IPublication publication)
    {
        try
        {
            await StopDownload(new StopRequestDto
            {
                Provider = publication.Request.Provider,
                Id = publication.Id,
                DeleteFiles = true,
            });
        }
        catch (NotFoundException)
        {
            _logger.LogTrace("{Id} - {Title} was already stopped", publication.Id, publication.Title);
        }
    }

    private static void SetFailureReason(IPublication publication, Exception ex)
    {
        if (publication is Publication p) p.FailureReason ??= ex.Message;
    }

    private async Task<Publication> CreatePublication(DownloadRequestDto request)
    {
        var scope = _scopeFactory.CreateScope();
        var settingsService = scope.ServiceProvider.GetRequiredService<ISettingsService>();

        var downloadDir = await settingsService.GetSettingAsync(ServerSettingKeys.DownloadDir);

        var publication = new Publication(scope, request.Provider, request, downloadDir);

        return publication;
    }
}
