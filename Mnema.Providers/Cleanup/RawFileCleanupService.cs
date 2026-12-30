using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Abstractions;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Mnema.API.Content.Downloads;
using Mnema.API.Content.Parsing;
using Mnema.API.Content.Releases;
using Mnema.API.Data;
using Mnema.API.Metadata;
using Mnema.API.Notifications;
using Mnema.API.Settings;
using Mnema.Common.Exceptions;
using Mnema.Common.Extensions;
using Mnema.Common.Helpers;
using Mnema.Models.DTOs.Content;
using Mnema.Models.Entities;
using Mnema.Models.Entities.Content;
using Mnema.Models.Enums;
using Mnema.Models.External;
using Mnema.Models.Internal;
using Mnema.Models.Publication;
using Mnema.Providers.Managers.Dropped;
using Mnema.Providers.Managers.QBit;
using Publication = Mnema.Providers.Managers.Publication.Publication;

namespace Mnema.Providers.Cleanup;

internal class RawFileCleanupService(
    ILogger<RawFileCleanupService> logger,
    INamingService namingService,
    IParserService parserService,
    IFileSystem fileSystem,
    IMetadataService metadataService,
    ApplicationConfiguration configuration,
    ISettingsService settingsService,
    IUnitOfWork unitOfWork,
    IEnumerable<IFormatHandler> formatHandlers,
    IMetadataResolver metadataResolver,
    IMessageService messageService,
    IUpgradeService upgradeService
) : ICleanupService
{
    private readonly Dictionary<Format, IFormatHandler> _handlers = formatHandlers.ToDictionary(h => h.SupportedFormat);
    private readonly SemaphoreSlim _progressLock = new(1, 1);

    public async Task CleanupAsync(IContent content, CancellationToken cancellationToken = default)
    {

        var request = content.Request;
        var context = await BuildCleanupContextAsync(request, content);

        logger.LogDebug("[{Title}/{Id}] Cleaning up content - {Dir}", content.Title, content.Id, context.DownloadDirectory);

        await ProcessFilesAsync(context);
    }

    private async Task<CleanupContext> BuildCleanupContextAsync(DownloadRequestDto request, IContent content)
    {
        if (content == null) throw new ArgumentNullException(nameof(content));

        var configuredDownloadDir = await settingsService.GetSettingAsync(ServerSettingKeys.DownloadDir);
        var preferences = await unitOfWork.SettingsRepository.GetPreferencesAsync();

        var series = await metadataResolver.ResolveSeriesAsync(request.Provider, request.Metadata);
        if (content is ExternalDownloadContent torrent)
        {
            torrent.Series = series;
        }

        var format = request.Metadata.GetKey(RequestConstants.FormatKey);
        var contentFormat = request.Metadata.GetKey(RequestConstants.ContentFormatKey);

        var title = ResolveTitle(request, series, content, contentFormat);
        var destDir = PrepareDestinationDirectory(request, title);

        // The download directory of a publication is where it ends up in the library
        var downloadDir = content is Publication publication ? publication.StagingRoot : content.DownloadDir;
        // qBittorrent reports where the files are on disk. Other content may start with a / while being relative
        var isPathOnDisk = content is ExternalDownloadContent && Path.IsPathFullyQualified(downloadDir);
        if (!isPathOnDisk && !PathHelper.IsUnder(downloadDir, configuredDownloadDir))
        {
            downloadDir = Path.Join(configuredDownloadDir, downloadDir);
        }

        return new CleanupContext(
            content,
            Request: request,
            Series: series,
            Preferences: preferences,
            Format: format,
            ContentFormat: contentFormat,
            Title: title,
            DestinationDirectory: destDir,
            DownloadDirectory: downloadDir
        );
    }

    private string ResolveTitle(DownloadRequestDto request, Series? series, IContent content, ContentFormat contentFormat)
    {
        return request.Metadata.GetKey(RequestConstants.TitleOverride)
            .OrNonEmpty(
                series?.Title,
                parserService.ParseSeries(content.Title, contentFormat),
                request.TempTitle
            );
    }

    private string PrepareDestinationDirectory(DownloadRequestDto request, string title)
    {
        var destDir = configuration.FullPath(request.SeriesDirectory(title));

        if (!fileSystem.Directory.Exists(destDir))
            fileSystem.Directory.CreateDirectory(destDir);

        return destDir;
    }

    private async Task ProcessFilesAsync(CleanupContext context)
    {
        var validFiles = await GetFilesToProcessAsync(context);
        if (validFiles.Count == 0)
        {
            logger.LogWarning("[{Title}/{Id}] No files found in directory {Directory} that match the format",
                context.Title, context.Content.Id, context.DownloadDirectory);
            return;
        }

        var amountOfProcessors = Environment.ProcessorCount;
        var usingCount = Math.Max(1, amountOfProcessors / 2);

        var parallelOptions = new ParallelOptions { MaxDegreeOfParallelism = usingCount };

        logger.LogTrace("[{Title}/{Id}] Going to use {Cores} / {TotalCores} to cleanup {FileCount} files",
            context.Title, context.Content.Id, usingCount, amountOfProcessors, validFiles.Count);

        var failures = new ConcurrentQueue<Exception>();

        await Parallel.ForEachAsync(validFiles, parallelOptions, async (f, _) =>
        {
            try
            {
                await ProcessSingleFileAsync(context, f);
            }
            catch (Exception ex)
            {
                // The other files can still be imported
                logger.LogError(ex, "[{Title}/{Id}] Failed to import {FileName}", context.Title, context.Content.Id, f.SourceFile);
                failures.Enqueue(ex);
            }
        });

        if (failures.Count == 1)
        {
            ExceptionDispatchInfo.Throw(failures.First());
        }

        if (!failures.IsEmpty)
        {
            throw new AggregateException(failures);
        }
    }

    private async Task<List<FileToProcess>> GetFilesToProcessAsync(CleanupContext context)
    {
        var externalDownloadId = context.Request.GetKey(RequestConstants.ExternalDownloadId);
        if (externalDownloadId is not null)
        {
            var externalDownload = await unitOfWork.ExternalDownloadRepository.GetById(externalDownloadId.Value);
            if (externalDownload == null)
                throw new MnemaException($"Failed to find external download {externalDownloadId.Value} linked to {context.Title}");

            context.ExternalDownload = externalDownload;

            return CreatePaths(externalDownload.Files);
        }

        var droppedContentId = context.Request.GetKey(RequestConstants.DroppedContentId);
        if (droppedContentId is not null)
        {
            var droppedContent = await unitOfWork.DroppedContentRepository.GetById(droppedContentId.Value);
            if (droppedContent == null)
                throw new MnemaException(
                    $"Failed to find dropped content {droppedContentId.Value} linked to {context.Title}");

            context.DroppedContent = droppedContent;

            return CreatePaths(droppedContent.Files);
        }

        logger.LogWarning("No linked content found, what's going on? Falling back to directory parsing");

        var files = fileSystem.Directory.GetFiles(context.DownloadDirectory, "*", SearchOption.AllDirectories);
        var allowedExtensions = parserService.FileExtensionsForFormat(context.Format);

        return files
            .Where(f => Filter(allowedExtensions, f))
            .Select(f => new FileToProcess(f, null))
            .ToList();

        List<FileToProcess> CreatePaths(List<DownloadFile> downloadFiles) => downloadFiles
            .Where(f => f is { Selected: true, Processed: false })
            .Select(f => new FileToProcess(Path.Join(context.DownloadDirectory, f.FullPath), f))
            .ToList();

        bool Filter(Regex ext, string f)
        {
            var allowed = ext.IsMatch(fileSystem.Path.GetExtension(f));
            if (!allowed)
            {
                logger.LogDebug("[{Title}/{Id}] Skipping file {FileName} as it does not match the format {Format}",
                    context.Title, context.Series?.Id, f, context.Format);
            }

            return allowed;
        }
    }

    private async Task ProcessSingleFileAsync(CleanupContext context, FileToProcess file)
    {
        var sourceFile = file.SourceFile;

        if (!fileSystem.File.Exists(sourceFile))
        {
            throw new FileNotFoundException($"{fileSystem.Path.GetFileName(sourceFile)} is missing from the download directory", sourceFile);
        }

        var ignoreNonMatched = context.Request.Metadata.GetKey(RequestConstants.IgnoreNonMatchedVolumes);

        logger.LogTrace("Processing file {FileName} for cleanup", sourceFile);
        var sw = Stopwatch.StartNew();

        var fileName = fileSystem.Path.GetFileName(sourceFile);

        IHasPositionMarkers markers = file.DownloadFile is { } downloadFile
            ? ResolveMarkers(downloadFile)
            : parserService.FullParse(fileName, context.ContentFormat);

        var chapter = parserService.FindMatch(context.Series?.Chapters ?? [], markers);

        if (chapter == null && ignoreNonMatched && context.Series?.Chapters.Count > 0)
        {
            logger.LogDebug("[{Title}/{Id}] Skipping file {FileName} as it could not be matched",
                context.Title, context.Series?.Id, fileName);
            await MarkFileProcessedAsync(context, file, markers, null);
            return;
        }

        chapter ??= new Chapter
        {
            Id = string.Empty,
            Title = string.Empty,
            VolumeMarker = markers.VolumeMarker,
            ChapterMarker = markers.ChapterMarker,
        };

        var chapterFileName = namingService.GetChapterFileName(context.Preferences, context.Title, chapter, context.ContentFormat);
        var destPath = fileSystem.Path.Join(context.DestinationDirectory, PathHelper.SanitizeSegment(chapterFileName) + context.Format.FileExt());

        var replacedPath = file.DownloadFile?.ReplacesPath is { } path ? configuration.FullPath(path) : null;
        if (!await MayReplaceAsync(context, file, replacedPath, destPath))
        {
            logger.LogDebug("[{Title}/{Id}] Skipping file {FileName}, the one in the library is better or not from a torrent",
                context.Title, context.Content.Id, fileName);
            await MarkFileProcessedAsync(context, file, markers, null);
            return;
        }

        var comicInfo = metadataService.CreateComicInfo(
            context.Preferences,
            context.Request,
            context.Title,
            context.Series,
            chapter
        );

        var coverUrl = chapter.CoverUrl.OrNonEmpty(context.Series?.CoverUrl);

        await HandleFormatAsync(context, sourceFile, destPath, replacedPath, coverUrl, comicInfo);

        logger.LogDebug("Finished processing file {FileName} -> {DestPath} for cleanup in {Elapsed}",
            sourceFile, destPath, sw.Elapsed.ToReadableString());

        await MarkFileProcessedAsync(context, file, markers, configuration.UserPath(destPath));
    }

    private async Task MarkFileProcessedAsync(CleanupContext context, FileToProcess file, IHasPositionMarkers markers, string? importedPath)
    {
        if (file.DownloadFile is null)
        {
            if (context.Content is Publication publication)
            {
                publication.TrackedFiles.Add(new TrackedFile
                {
                    FileName = fileSystem.Path.GetFileName(file.SourceFile),
                    SourcePath = fileSystem.Path.GetRelativePath(context.DownloadDirectory, file.SourceFile),
                    FileSize = fileSystem.FileInfo.New(file.SourceFile).Length,
                    VolumeMarker = markers.VolumeMarker,
                    ChapterMarker = markers.ChapterMarker,
                    State = importedPath == null ? AcquiredFileState.Skipped : AcquiredFileState.Imported,
                    ImportedPath = importedPath,
                });
            }

            return;
        }

        await _progressLock.WaitAsync();
        try
        {
            file.DownloadFile.Processed = true;
            file.DownloadFile.ImportedPath = importedPath;

            if (context.ExternalDownload is not null)
                unitOfWork.ExternalDownloadRepository.Update(context.ExternalDownload);
            else if (context.DroppedContent is not null)
                unitOfWork.DroppedContentRepository.Update(context.DroppedContent);

            await unitOfWork.CommitAsync();

            await messageService.UpdateContent(context.Content.DownloadInfo);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "An error occured updating download progress");
        }
        finally
        {
            _progressLock.Release();
        }
    }

    private async Task HandleFormatAsync(
        CleanupContext context,
        string sourceFile,
        string destPath,
        string? replacedPath,
        string? coverUrl,
        ComicInfo? comicInfo)
    {
        if (!_handlers.TryGetValue(context.Format, out var handler))
        {
            logger.LogWarning("No handler found for format {Format}", context.Format);
            return;
        }

        var tempPath = TempPath(destPath);
        var replaces = fileSystem.File.Exists(destPath) || (replacedPath != null && fileSystem.File.Exists(replacedPath));

        var handlerContext = new FormatHandlerContext(
            sourceFile,
            tempPath,
            coverUrl,
            comicInfo,
            context.Preferences,
            context.Request
        );

        try
        {
            await handler.HandleAsync(handlerContext);

            if (replaces && !await handler.IsReadable(tempPath))
                throw new MnemaException($"{fileSystem.Path.GetFileName(sourceFile)} is empty or damaged, keeping the current file");

            fileSystem.File.Move(tempPath, destPath, overwrite: true);
        }
        catch
        {
            if (fileSystem.File.Exists(tempPath))
                fileSystem.File.Delete(tempPath);

            throw;
        }

        // The name changed. Some file systems ignore casing, where this would delete the new file
        if (replacedPath != null && !IsSamePath(replacedPath, destPath) && fileSystem.File.Exists(replacedPath))
        {
            try
            {
                fileSystem.File.Delete(replacedPath);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                logger.LogWarning(ex, "Imported {DestPath}, but {ReplacedPath} could not be removed", destPath, replacedPath);
            }
        }
    }

    private static bool IsSamePath(string first, string second)
        => string.Equals(first.Normalize(), second.Normalize(), StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// In the same directory, so moving it is instant. The name is short as the destination may be at the length limit
    /// </summary>
    private string TempPath(string destPath)
    {
        var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(destPath)))[..16];
        return fileSystem.Path.Join(fileSystem.Path.GetDirectoryName(destPath), $".mnema-{hash}.tmp");
    }

    /// <summary>
    /// The library may have changed while a torrent was downloading
    /// </summary>
    private async Task<bool> MayReplaceAsync(CleanupContext context, FileToProcess file, string? replacedPath, string destPath)
    {
        if (file.DownloadFile is not { PickedByHand: false } downloadFile) return true;
        if (context.ExternalDownload?.AcquiredReleaseId is not { } releaseId) return true;

        var existingPaths = new[] { replacedPath, destPath }.OfType<string>()
            .Distinct()
            .Where(fileSystem.File.Exists)
            .ToList();

        await _progressLock.WaitAsync();
        try
        {
            foreach (var path in existingPaths)
            {
                if (!await upgradeService.MayReplace(releaseId, downloadFile.FullPath, configuration.UserPath(path)))
                {
                    return false;
                }
            }

            return true;
        }
        finally
        {
            _progressLock.Release();
        }
    }

    internal static IHasPositionMarkers ResolveMarkers(DownloadFile file) =>
        new MarkerPair(file.VolumeMarker ?? string.Empty, file.ChapterMarker ?? string.Empty);

    private sealed record FileToProcess(string SourceFile, DownloadFile? DownloadFile);

    private readonly record struct MarkerPair(string VolumeMarker, string ChapterMarker) : IHasPositionMarkers;
}


internal record CleanupContext(
    IContent Content,
    DownloadRequestDto Request,
    Series? Series,
    Preferences Preferences,
    Format Format,
    ContentFormat ContentFormat,
    string Title,
    string DestinationDirectory,
    string DownloadDirectory)
{
    public ExternalDownload? ExternalDownload { get; set; }
    public DroppedContent? DroppedContent { get; set; }

}
