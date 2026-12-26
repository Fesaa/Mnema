using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Channels;
using System.Threading.RateLimiting;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Mnema.API.Content.Providers;
using Mnema.API.Metrics;
using Mnema.Common;
using Mnema.Common.Exceptions;
using Mnema.Common.Extensions;
using Mnema.Common.Helpers;
using Mnema.Common.Metrics;
using Mnema.Models.DTOs.Content;
using Mnema.Models.Entities;
using Mnema.Models.Publication;

namespace Mnema.Providers.Managers.Publication;

internal sealed record IoWork(
    Preferences Preferences,
    Stream Stream,
    string FilePath,
    string Url,
    int Idx,
    string Format);

internal sealed record DownloadWork(int Idx, DownloadUrl Url);

internal sealed record DownloadContext
{
    public ChannelReader<DownloadWork> Reader { get; set; }
    public Chapter Chapter { get; init; }
    public CancellationTokenSource TokenSource { get; init; }
}

internal sealed record FailedChapter(Chapter Chapter, Exception Error);

internal partial class Publication
{
    private const int MaxFailedInARow = 5;

    internal TimeSpan ChapterRetryDelay { get; init; } = TimeSpan.FromSeconds(30);

    private readonly IHttpClientFactory _httpClientFactory =
        scope.ServiceProvider.GetRequiredService<IHttpClientFactory>();
    private readonly IIoHandler _ioHandler = scope.ServiceProvider.GetRequiredKeyedService<IIoHandler>(provider);

    public async Task DownloadContentAsync(CancellationTokenSource tokenSource)
    {
        if (State != ContentState.Waiting && State != ContentState.Ready)
        {
            _logger.LogWarning("[{Title}/{Id}] Publication is not in a valid state ({State}) to start, ignoring request",
                Title, Id, State.ToString());
            return;
        }

        State = ContentState.Downloading;
        _downloadStarted = Stopwatch.GetTimestamp();

        _tokenSource = tokenSource;

        try
        {
            await Download();
        }
        // A request timing out is also a TaskCanceledException, but not a cancelled download
        catch (OperationCanceledException) when (_tokenSource.IsCancellationRequested)
        {
            /* Swallow */
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[{Title}/{Id}] An exception occurring download", Title, Id);
            await Cancel(ex);
        }
    }

    private async Task Download()
    {
        if (Series == null)
            throw new MnemaException("Publication is downloading before series has loaded");

        await _messageService.StateUpdate(Id, ContentState.Downloading);

        var hook = scope.ServiceProvider.GetKeyedService<IPreDownloadHook>(provider);
        if (hook != null) await hook.PreDownloadHook(this, scope, _tokenSource.Token);

        if (_userSelectedIds.Count > 0)
        {
            var initialSize = QueuedChapters.Count;

            QueuedChapters = Series.Chapters
                .Where(IsUpstreamChapter)
                .Select(c => c.Id)
                .Where(_userSelectedIds.Contains)
                .ToHashSet();

            _logger.LogDebug("[{Title}/{Id}] Chapters filtered after user selection. Old: {Old}, New: {New}", Title, Id, initialSize,
                QueuedChapters.Count);

            if (ToRemovePaths.Count > 0)
            {
                var paths = QueuedChapters
                    .Select(id => Series.Chapters.FirstOrDefault(c => c.Id == id))
                    .WhereNotNull()
                    .Select(c => _configuration.FullPath(ChapterUserPath(c)) + ".cbz")
                    .ToList();

                ToRemovePaths = ToRemovePaths
                    .Where(p => paths.Any(other => string.Equals(
                        PathHelper.Normalize(p), PathHelper.Normalize(other), PathHelper.PlatformComparison)))
                    .ToList();
            }
        }


        _logger.LogInformation(
            "[{Title}/{Id}] Will be downloading {Chapters}, and removing {ToDelete} chapters from {Provider} into {Dir}",
            Title, Id, QueuedChapters.Count, ToRemovePaths.Count, provider.ToString(), DownloadDir);

        _speedTracker = new SpeedTracker(QueuedChapters.Count);

        _connectionService.CommunicateDownloadStarted(DownloadInfo);

        var sw = Stopwatch.StartNew();

        _settings = await _settingsService.GetSettingsAsync(_tokenSource.Token);
        _limiter = new FixedWindowRateLimiter(new FixedWindowRateLimiterOptions
        {
            PermitLimit = _settings.MaxConcurrentImages,
            Window = TimeSpan.FromSeconds(1),
            QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
            QueueLimit = 10000
        });

        _ = Task.Run(SignalRUpdateLoop, _tokenSource.Token);

        await ProcessDownloads();

        if (_tokenSource.IsCancellationRequested) return;

        _logger.LogInformation("[{Title}/{Id}] Downloaded {Count} of {Total} chapters in {Elapsed}", Title, Id, DownloadedPaths.Count, QueuedChapters.Count, sw.Elapsed.ToReadableString());
        _downloadMetrics.RecordDownload(provider, MnemaMetrics.Success, Stopwatch.GetElapsedTime(_downloadStarted));

        State = ContentState.Cleanup;
        await _messageService.StateUpdate(Id, ContentState.Cleanup);

        await _publicationManager.StopDownload(StopRequest(false));
    }

    private async Task ProcessDownloads()
    {
        var failed = await DownloadChapters(QueuedChapters);

        if (failed.Count > 0 && !_tokenSource.IsCancellationRequested)
        {
            _logger.LogInformation("[{Title}/{Id}] {Count} chapters failed, trying them again in {Delay}",
                Title, Id, failed.Count, ChapterRetryDelay.ToReadableString());

            await Task.Delay(ChapterRetryDelay, _tokenSource.Token);
            failed = await DownloadChapters(failed.Select(f => f.Chapter.Id));
        }

        if (failed.Count == 0 || _tokenSource.IsCancellationRequested) return;

        if (DownloadedPaths.Count == 0)
        {
            await Cancel(failed[^1].Error);
            return;
        }

        foreach (var (chapter, error) in failed)
        {
            var userPath = ChapterUserPath(chapter);
            _downloadedChapters[userPath] = chapter;
            TrackChapter(userPath, null, error.Message);
        }
    }

    private async Task<List<FailedChapter>> DownloadChapters(IEnumerable<string> chapterIds)
    {
        List<FailedChapter> failed = [];
        var failedInARow = 0;
        var skipped = 0;

        foreach (var chapterId in chapterIds)
        {
            if (_tokenSource.Token.IsCancellationRequested) break;

            var chapter = Series!.Chapters.FirstOrDefault(c => c.Id == chapterId);
            if (chapter == null)
            {
                _logger.LogWarning("[{Title}/{Id}] Not downloading chapter with id {ChapterId}, no matching info found", Title, Id, chapterId);
                continue;
            }

            if (failedInARow >= MaxFailedInARow)
            {
                failed.Insert(skipped++, new FailedChapter(chapter, new MnemaException("Skipped, too many chapters failed in a row")));
                continue;
            }

            try
            {
                await DownloadChapter(chapter);
                failedInARow = 0;
            }
            catch (Exception ex) when (!_tokenSource.IsCancellationRequested)
            {
                _logger.LogWarning(ex, "[{Title}/{Id}] Failed to download {Chapter}", Title, Id, chapter);

                DiscardChapter(chapter);
                failed.Add(new FailedChapter(chapter, ex is OperationCanceledException ? new TimeoutException("The request timed out", ex) : ex));
                failedInARow++;
            }

            await _messageService.UpdateContent(DownloadInfo);
        }

        return failed;
    }

    private void DiscardChapter(Chapter chapter)
    {
        _speedTracker!.ClearIntermediate();

        var userPath = ChapterUserPath(chapter);
        DownloadedPaths.Remove(userPath);
        _downloadedChapters.Remove(userPath);

        // Failed before anything was written
        if (!_stagingPaths.Remove(userPath, out var chapterPath)) return;

        try
        {
            if (_fileSystem.Directory.Exists(chapterPath))
                _fileSystem.Directory.Delete(chapterPath, true);

            // Direct downloads are a file next to the directory
            foreach (var file in _fileSystem.Directory.GetFiles(StagingRoot)
                         .Where(f => _fileSystem.Path.GetFileNameWithoutExtension(f) == _fileSystem.Path.GetFileName(chapterPath)))
            {
                _fileSystem.File.Delete(file);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "[{Title}/{Id}] Failed to remove partial chapter {Path}", Title, Id, chapterPath);
        }
    }

    private static bool IsValidUrl(string url)
    {
        if (string.IsNullOrWhiteSpace(url)) return false;

        // Second http, merged links (AthreaScans nonsense)
        if (url.IndexOf("http", 4, StringComparison.OrdinalIgnoreCase) != -1)
            return false;

        return true;
    }

    private async Task DownloadChapter(Chapter chapter)
    {
        var urls = await _repository.ChapterUrls(Request.Metadata, chapter, _tokenSource.Token);

        if (urls.Count == 0)
            throw new MnemaException("Chapter has no urls to download. Unexpected? Report this!");

        var chapterPath = ChapterPath(chapter);
        _fileSystem.Directory.CreateDirectory(chapterPath);

        // Mark as downloaded as soon as the directory is created as we need to remove it in case of an error
        var userPath = ChapterUserPath(chapter);
        DownloadedPaths.Add(userPath);
        _stagingPaths[userPath] = chapterPath;
        _downloadedChapters[userPath] = chapter;

        try
        {
            await WriteMetadataForChapter(chapter);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "[{Title}/{Id}] An exception occured while writing metadata", Title, Id);
        }

        _logger.LogTrace("[{Title}/{Id}] Starting download of chapter {ChapterMarker} with {Count} urls",
            Title, Id, chapter.ChapterMarker, urls.Count);

        var sw = Stopwatch.StartNew();

        _speedTracker!.SetIntermediate(urls.Count);

        var urlChannel = BuildUrlChannel(urls, chapter);
        using var chapterTokenSource = CancellationTokenSource.CreateLinkedTokenSource(_tokenSource.Token);

        await Task.WhenAll(Enumerable.Range(0, _settings.MaxConcurrentImages)
            .Select(_ => DownloadWorker(new DownloadContext
            {
                Reader = urlChannel.Reader,
                Chapter = chapter,
                TokenSource = chapterTokenSource,
            })));

        _logger.LogTrace("[{Title}/{Id}] Finished downloading chapter {Chapter} in {Elapsed}", Title, Id, chapter.ChapterMarker, sw.Elapsed.ToReadableString());

        if (!_tokenSource.IsCancellationRequested)
        {
            _downloadMetrics.RecordChapter(provider, sw.Elapsed);
        }

        if (urls.Count < 5) await Task.Delay(TimeSpan.FromSeconds(1));

        _speedTracker!.ClearIntermediate();
        _speedTracker!.Increment();
    }

    private async Task DownloadWorker(DownloadContext ctx)
    {
        try
        {
            var failedTasks = await ProcessDownloadsAsync(ctx, false);

            if (failedTasks.Count == 0 || ctx.TokenSource.IsCancellationRequested) return;

            _logger.LogDebug("[{Title}/{Id}] Some tasks failed to complete, retrying. Count: {Count}", Title, Id,
                failedTasks.Count);

            var retryChannel = Channel.CreateUnbounded<DownloadWork>();
            foreach (var task in failedTasks) retryChannel.Writer.TryWrite(task);
            retryChannel.Writer.Complete();

            ctx.Reader = retryChannel.Reader;
            await ProcessDownloadsAsync(ctx, true);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ctx.TokenSource.IsCancellationRequested)
        {
            if (_tokenSource.IsCancellationRequested) return;

            // No use in downloading the other images
            await ctx.TokenSource.CancelAsync();
            throw;
        }
    }

    private async Task<List<DownloadWork>> ProcessDownloadsAsync(DownloadContext ctx, bool isRetry)
    {
        var failedTasks = new List<DownloadWork>();
        var client = _httpClientFactory.CreateClient(provider.ToString());

        await foreach (var task in ctx.Reader.ReadAllAsync(ctx.TokenSource.Token))
        {
            if (ctx.TokenSource.Token.IsCancellationRequested) return failedTasks;

            using var lease = await _limiter!.AcquireAsync(cancellationToken: ctx.TokenSource.Token);
            if (!lease.IsAcquired)
            {
                _logger.LogWarning("[{Title}/{Id}] Failed to acquire rate limiter lease for {Url}", Title, Id, task.Url);
                _downloadMetrics.RecordImage(provider, DownloadMetrics.ImageNoLease);
                if (!isRetry) failedTasks.Add(task);
                continue;
            }

            var url = isRetry && !string.IsNullOrEmpty(task.Url.FallbackUrl) ? task.Url.FallbackUrl : task.Url.Url;

            _logger.LogTrace("[{Title}/{Id}] Processing task {Idx} with URL {Url}", Title, Id, task.Idx, url);

            try
            {
                await using var stream = await client.GetStreamAsync(url, ctx.TokenSource.Token);
                var work = new IoWork(
                    Preferences,
                    stream,
                    ChapterPath(ctx.Chapter),
                    url,
                    task.Idx,
                    task.Url.Format);

                await _ioHandler.HandleIoWork(Title, Id, work, ctx.TokenSource);

                _speedTracker!.IncrementIntermediate();
                _downloadMetrics.RecordImage(provider, DownloadMetrics.ImageSuccess);
            }
            catch (OperationCanceledException) when (ctx.TokenSource.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                if (ctx.TokenSource.IsCancellationRequested) return failedTasks;

                if (isRetry)
                {
                    _downloadMetrics.RecordImage(provider, DownloadMetrics.ImageFailed);
                    throw;
                }

                _logger.LogWarning("[{Title}/{Id}] Task {Idx} on {Url} for {Chapter} has failed failed for the first time, retrying later: {Message}",
                    Title, Id, task.Idx, url, ctx.Chapter, ex.Message);
                _downloadMetrics.RecordImage(provider, DownloadMetrics.ImageRetried);
                failedTasks.Add(task);
            }
        }

        return failedTasks;
    }

    private Channel<DownloadWork> BuildUrlChannel(IEnumerable<DownloadUrl> urls, Chapter chapter)
    {
        var channel = Channel.CreateUnbounded<DownloadWork>();

        var idx = 0;
        foreach (var url in urls)
        {
            if (!IsValidUrl(url.Url) && !IsValidUrl(url.FallbackUrl))
            {
                _logger.LogError("[{Title}/{Id}] Skipping {Url} for chapter {Chapter} as it's invalid",
                    Title, Id, url, chapter.Id);
                continue;
            }

            if (!channel.Writer.TryWrite(new DownloadWork(++idx, url)))
            {
                _logger.LogWarning("[{Title}/{Id}] Failed to write {Url} to channel", Title, Id, url);
            }
        }

        channel.Writer.Complete();

        return channel;
    }

    private async Task SignalRUpdateLoop()
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(2));

        try
        {
            while (await timer.WaitForNextTickAsync(_tokenSource.Token))
                await _messageService.UpdateContent(DownloadInfo);
        }
        catch (OperationCanceledException)
        {
            /* Ignored */
        }
    }
}
