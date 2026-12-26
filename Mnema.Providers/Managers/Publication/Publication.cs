using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Abstractions;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using System.Threading.RateLimiting;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Mnema.API.Connections;
using Mnema.API.Content.Downloads;
using Mnema.API.Content.Providers;
using Mnema.API.Content.Publication;
using Mnema.API.Content.Releases;
using Mnema.API.Data;
using Mnema.API.Metrics;
using Mnema.API.Notifications;
using Mnema.API.Settings;
using Mnema.Common;
using Mnema.Common.Extensions;
using Mnema.Common.Helpers;
using Mnema.Common.Metrics;
using Mnema.Models.DTOs;
using Mnema.Models.DTOs.Content;
using Mnema.Models.Entities.Content;
using Mnema.Models.Entities;
using Mnema.Models.Enums;
using Mnema.Models.Internal;
using Mnema.Models.Publication;
using System.Collections.Concurrent;

namespace Mnema.Providers.Managers.Publication;

internal partial class Publication(
    IServiceScope scope,
    Provider provider,
    DownloadRequestDto request,
    string downloadDir
) : IPublication
{
    private readonly ApplicationConfiguration _configuration =
        scope.ServiceProvider.GetRequiredService<ApplicationConfiguration>();

    private readonly IConnectionService _connectionService =
        scope.ServiceProvider.GetRequiredService<IConnectionService>();

    private readonly IFileSystem _fileSystem = scope.ServiceProvider.GetRequiredService<IFileSystem>();

    private readonly ILogger<Publication> _logger = scope.ServiceProvider.GetRequiredService<ILogger<Publication>>();
    private readonly IMessageService _messageService = scope.ServiceProvider.GetRequiredService<IMessageService>();

    private readonly IPublicationManager _publicationManager =
        (IPublicationManager)scope.ServiceProvider.GetRequiredKeyedService<IContentManager>(provider);

    private readonly IRepository _repository = scope.ServiceProvider.GetRequiredKeyedService<IRepository>(provider);
    private readonly ISettingsService _settingsService = scope.ServiceProvider.GetRequiredService<ISettingsService>();
    private readonly IUnitOfWork _unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

    private readonly DownloadMetrics _downloadMetrics = scope.ServiceProvider.GetRequiredService<DownloadMetrics>();
    private long _downloadStarted;

    // Only set once the download starts
    private FixedWindowRateLimiter? _limiter;

    /// <summary>
    ///     List of <see cref="Chapter.Id" /> that are queued for downloading
    /// </summary>
    internal ISet<string> QueuedChapters = new HashSet<string>();

    internal int ReDownloads = 0;

    private ServerSettingsDto _settings = null!;
    private SpeedTracker? _speedTracker;

    private CancellationTokenSource _tokenSource = new();

    /// <summary>
    ///     List of <see cref="Chapter.Id" /> selected by the user in the UI
    /// </summary>
    private List<string> _userSelectedIds = [];

    internal Preferences Preferences = null!;
    internal Series? Series { get; set; }

    /// <summary>
    ///     List of directory paths pointing to chapters we've downloaded this run
    /// </summary>
    private IList<string> DownloadedPaths { get; } = [];

    /// <summary>
    ///     List of paths pointing to chapters already on disk before this run
    /// </summary>
    private IList<OnDiskContent> ExistingContent { get; set; } = [];

    /// <summary>
    ///     List of paths pointing to chapters that got replaced this run
    /// </summary>
    internal IList<string> ToRemovePaths { get; set; } = [];

    /// <summary>
    ///     The paths from <see cref="ToRemovePaths" /> that were removed during cleanup
    /// </summary>
    internal List<string> RemovedPaths { get; } = [];

    /// <summary>
    ///     The path on disk each <see cref="Chapter.Id" /> replaces
    /// </summary>
    private readonly Dictionary<string, string> _replacedPaths = new();

    /// <summary>
    ///     What happened to each file during cleanup
    /// </summary>
    internal ConcurrentBag<TrackedFile> TrackedFiles { get; } = [];

    /// <summary>
    ///     The chapters that failed and why, for the notification once the download finished
    /// </summary>
    private readonly List<ChapterProblem> _problems = [];

    /// <summary>
    ///     Why the download was stopped, null if it finished or was cancelled
    /// </summary>
    internal string? FailureReason { get; set; }

    public DownloadRequestDto Request { get; } = request;

    public async Task Cleanup()
    {
        if (DownloadedPaths.Count == 0)
        {
            _logger.LogDebug("[{Title}/{Id}] No newly downloaded items", Title, Id);
            return;
        }

        var sw = Stopwatch.StartNew();

        var baseDir = _configuration.FullPath(DownloadDir);
        if (!_fileSystem.Directory.Exists(baseDir))
        {
            _logger.LogDebug("[{Title}/{Id}] Base directory {Dir} does not exist, creating", Title, Id, baseDir);
            _fileSystem.Directory.CreateDirectory(baseDir);
        }

        List<string> importedPaths = [];
        HashSet<string> safeToRemove = [];

        foreach (var path in DownloadedPaths)
        {
            var tempPath = _fileSystem.Path.Join(baseDir, $".mnema-{Guid.NewGuid():N}.tmp");

            _logger.LogTrace("[{Title}/{Id}] Finalizing chapter {Path}", Title, Id, path);

            try
            {
                var src = _stagingPaths.GetValueOrDefault(path) ?? _fileSystem.Path.Join(StagingRoot, path);
                var dest = _configuration.FullPath(path) + ".cbz";

                if (!_fileSystem.Directory.Exists(src))
                {
                    _logger.LogWarning("[{Title}/{Id}] Source directory {Dir} does not exist, skipping", Title, Id, src);
                    TrackChapter(path, null, "The downloaded files are missing");
                    continue;
                }

                await ZipFile.CreateFromDirectoryAsync(src, tempPath, CompressionLevel.Optimal, false);
                _fileSystem.File.Move(tempPath, dest, true);

                importedPaths.Add(dest);
                if (_downloadedChapters.TryGetValue(path, out var chapter) && _replacedPaths.TryGetValue(chapter.Id, out var replaced))
                    safeToRemove.Add(replaced);

                TrackChapter(path, dest);

                _fileSystem.Directory.Delete(src, true);
            }
            catch (Exception ex)
            {
                TrackChapter(path, null, ex.Message);
                _logger.LogError(ex, "[{Title}/{Id}] An exception occured finishing up a chapter at {Path}", Title, Id, path);

                if (_fileSystem.File.Exists(tempPath))
                    _fileSystem.File.Delete(tempPath);
            }
        }

        foreach (var path in ToRemovePaths.Where(safeToRemove.Contains)
                     .Where(p => !importedPaths.Any(p.PathEquals)))
        {
            _logger.LogTrace("[{Title}/{Id}] Removing old chapter on {Path}", Title, Id, path);

            try
            {
                _fileSystem.File.Delete(path);
                RemovedPaths.Add(path);
            }
            catch (IOException ex)
            {
                _logger.LogError(ex, "[{Title}/{Id}] Failed to delete old file {File}", Title, Id, path);
            }
        }

        try
        {
            if (_fileSystem.Directory.Exists(StagingRoot) && !_fileSystem.Directory.EnumerateFileSystemEntries(StagingRoot).Any())
                _fileSystem.Directory.Delete(StagingRoot);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "[{Title}/{Id}] Failed to remove staging directory {Dir}", Title, Id, StagingRoot);
        }

        _logger.LogDebug("[{Title}/{Id}] Cleanup finished in {Elapsed}, removed {Deleted} old files, added {New} new files",
            Title, Id, sw.Elapsed.ToReadableString(), RemovedPaths.Count, DownloadedPaths.Count);

        NotifyFinished();
    }

    internal void NotifyFinished()
        => _connectionService.CommunicateDownloadFinished(DownloadInfo with { Problems = Problems() });

    private DownloadProblems? Problems()
    {
        if (_problems.Count == 0) return null;

        var imported = TrackedFiles.Count(f => f.State == AcquiredFileState.Imported);
        return new DownloadProblems(imported, TrackedFiles.Count, _problems);
    }

    private void TrackChapter(string path, string? importedPath, string? error = null)
    {
        if (TrackedFiles.Any(f => f.SourcePath == path)) return;

        var chapter = _downloadedChapters.GetValueOrDefault(path);

        if (error != null)
        {
            _problems.Add(new ChapterProblem(chapter?.Id ?? string.Empty, _fileSystem.Path.GetFileName(path), error));
        }

        TrackedFiles.Add(new TrackedFile
        {
            FileName = chapter?.Title is { Length: > 0 } title ? title : _fileSystem.Path.GetFileName(path),
            SourcePath = path,
            FileSize = importedPath == null ? 0 : _fileSystem.FileInfo.New(importedPath).Length,
            VolumeMarker = chapter?.VolumeMarker ?? string.Empty,
            ChapterMarker = chapter?.ChapterMarker ?? string.Empty,
            State = importedPath == null ? AcquiredFileState.Failed : AcquiredFileState.Imported,
            ImportedPath = importedPath == null ? null : _configuration.UserPath(importedPath),
            ReleaseId = chapter?.Id,
        });
    }

    public ContentState State { get; private set; } = ContentState.Queued;

    public DownloadInfo DownloadInfo => new()
    {
        Provider = provider,
        Id = Id,
        ContentState = State,
        Name = Title,
        Description = Series?.Summary,
        ImageUrl = Series?.NonProxiedCoverUrl ?? Series?.CoverUrl,
        RefUrl = Series?.RefUrl,
        Size = _userSelectedIds.Count > 0 ? $"{_userSelectedIds.Count} Chapters" : $"{QueuedChapters.Count} Chapters",
        ReDownloadSize = $"{ReDownloads} Chapters",
        TotalSize = $"{Series?.Chapters.Count ?? 0} Chapters",
        Downloading = State == ContentState.Downloading,
        Progress = Math.Floor(_speedTracker?.Progress() ?? 0),
        Estimated = _speedTracker?.EstimatedTimeRemaining() ?? 0,
        SpeedType = SpeedType.Images,
        Speed = Math.Floor(_speedTracker?.IntermediateSpeed() ?? 0),
        DownloadDir = DownloadDir,
        MonitoredSeriesId = Request.GetKey(RequestConstants.MonitoredSeriesId),
        AllowedActions = ContentActions.ForPublication(State)
    };

    public string Id => Series != null ? Series.Id : Request.Id;

    public string Title => Series == null
        ? Request.GetKey(RequestConstants.TitleOverride).OrNonEmpty(Request.TempTitle, Request.Id)
        : Request.GetKey(RequestConstants.TitleOverride).OrNonEmpty(Series.Title, Request.Id);

    public string DownloadDir => Series != null ? Request.SeriesDirectory(Title) : Request.BaseDir;

    public Task Cancel() => Cancel(null);

    private int _cancelled = 0;

    private async Task Cancel(Exception? reason)
    {
        if (Interlocked.Exchange(ref _cancelled, 1) == 1)
            return;

        _logger.LogTrace("[{Title}/{Id}] Stopping download", Title, Id);

        if (_downloadStarted != 0 && State == ContentState.Downloading)
        {
            _downloadMetrics.RecordDownload(provider, reason == null ? MnemaMetrics.Cancelled : MnemaMetrics.Failed,
                Stopwatch.GetElapsedTime(_downloadStarted));
        }

        await _tokenSource.CancelAsync();

        if (reason != null)
        {
            FailureReason = reason.Message;
            _connectionService.CommunicateDownloadFailure(DownloadInfo, reason);
        }

        if (await _publicationManager.GetPublicationById(Id) == null) return;

        try
        {
            await _publicationManager.StopDownload(StopRequest(true));
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "[{Title}/{Id}] Failed to remove download", Title, Id);
        }
    }

    private OnDiskContent? GetContentByFileName(string fileName)
    {
        return ExistingContent.FirstOrDefault(c => c.FileName == fileName);
    }

    private OnDiskContent? GetContentByName(string name)
    {
        return ExistingContent.FirstOrDefault(c
            => c.SeriesName == name);
    }

    private OnDiskContent? GetContentByVolumeAndChapter(string volume, string chapter)
    {
        // OneShot can't be matched like this, needs to match on FileName
        if (string.IsNullOrEmpty(chapter)) return null;

        return ExistingContent.FirstOrDefault(c =>
        {
            if (c.Volume == volume && c.Chapter == chapter) return true;

            // Content has been assigned a volume
            if (string.IsNullOrEmpty(c.Volume) && !string.IsNullOrEmpty(volume) && c.Chapter == chapter) return true;

            // Content has had its volume removed
            if (!string.IsNullOrEmpty(c.Volume) && string.IsNullOrEmpty(volume) && c.Chapter == chapter) return true;

            return false;
        });
    }

    private StopRequestDto StopRequest(bool deleteFiles)
    {
        return new StopRequestDto
        {
            Provider = provider,
            Id = Id,
            DeleteFiles = deleteFiles,
        };
    }

    public async ValueTask DisposeAsync()
    {
        if (_limiter != null) await _limiter.DisposeAsync();
        await CastAndDispose(_tokenSource);
        await CastAndDispose(scope);

        return;

        static async ValueTask CastAndDispose(IDisposable resource)
        {
            if (resource is IAsyncDisposable resourceAsyncDisposable)
                await resourceAsyncDisposable.DisposeAsync();
            else
                resource.Dispose();
        }
    }
}
