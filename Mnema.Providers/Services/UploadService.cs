using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO.Abstractions;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Hangfire;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Mnema.API.Connections;
using Mnema.API.Content.Downloads;
using Mnema.API.Content.Parsing;
using Mnema.API.Content.Releases;
using Mnema.API.Content.Scanning;
using Mnema.API.Data;
using Mnema.API.Metadata;
using Mnema.API.Monitoring;
using Mnema.API.Notifications;
using Mnema.API.Settings;
using Mnema.Common;
using Mnema.Common.Exceptions;
using Mnema.Common.Extensions;
using Mnema.Common.Helpers;
using Mnema.Models.DTOs.Content;
using Mnema.Models.Entities.Content;
using Mnema.Models.Enums;
using Mnema.Providers.Cleanup;
using Mnema.Providers.Extensions;
using Mnema.Providers.Managers.Dropped;

namespace Mnema.Providers.Services;

internal class UploadService(
    ILogger<UploadService> logger,
    IUnitOfWork unitOfWork,
    IMetadataResolver metadataResolver,
    IMessageService messageService,
    IConnectionService connectionService,
    IScannerService scannerService,
    IFileSystem fileSystem,
    ISettingsService settingsService,
    IParserService parserService,
    IAcquisitionTracker acquisitionTracker,
    [FromKeyedServices(ICleanupService.RawFileCleanupServiceKey)] ICleanupService cleanupService
) : IUploadService
{
    /// <summary>
    /// Remove staged uploads after 1h
    /// </summary>
    private static readonly TimeSpan StagedUploadLifetime = TimeSpan.FromHours(1);

    public async Task<StagedUploadDto?> UploadForMonitoredSeries(Guid monitoredSeriesId, IList<UploadFile> files, bool start, CancellationToken cancellationToken)
    {
        if (files.Count <= 0) throw new BadRequestException("No files uploaded");

        var existing = await unitOfWork.DroppedContentRepository.GetByMonitoredSeriesIdAsync(monitoredSeriesId, cancellationToken);
        if (existing is { AwaitingStart: false })
        {
            throw new BadRequestException("A dropped content import for this monitored series is already running. Please wait");
        }

        if (existing != null)
        {
            await Cancel(existing.Id, cancellationToken);
        }

        var monitoredSeries = await unitOfWork.MonitoredSeriesRepository.GetById(monitoredSeriesId, ct: cancellationToken);
        if (monitoredSeries is null) throw new NotFoundException();

        var droppedContent = new DroppedContent
        {
            MonitoredSeriesId = monitoredSeriesId,
            Title = monitoredSeries.Title,
            Summary = monitoredSeries.Summary,
            BaseDir = monitoredSeries.BaseDir,
            CoverUrl = monitoredSeries.CoverUrl,
            Metadata = monitoredSeries.MetadataForDownloadRequest(),
            Files = await SaveDroppedFiles(monitoredSeriesId.ToString(), files, monitoredSeries.ContentFormat, parseMarkers: true, cancellationToken),
        };

        return await SaveDroppedContent(droppedContent, start, cancellationToken);
    }

    public async Task<StagedUploadDto?> UploadForExternalId(MetadataProvider provider, string externalId, MetadataKind kind, string baseDir, IList<UploadFile> files, bool start, CancellationToken cancellationToken)
    {
        if (files.Count <= 0 || string.IsNullOrWhiteSpace(externalId) || string.IsNullOrEmpty(baseDir))
            throw new BadRequestException("Files, an external id and a base directory are required");

        if (PathHelper.ContainsTraversal(baseDir))
            throw new BadRequestException("Invalid base directory");

        var metadata = new MetadataBag();
        switch (provider)
        {
            case MetadataProvider.Hardcover when kind == MetadataKind.Book:
                metadata.SetKey(RequestConstants.HardcoverBookIdKey, externalId);
                break;
            case MetadataProvider.Hardcover:
                metadata.SetKey(RequestConstants.HardcoverSeriesIdKey, externalId);
                break;
            case MetadataProvider.Mangabaka when kind == MetadataKind.Book:
                throw new BadRequestException("Mangabaka has no standalone books");
            case MetadataProvider.Mangabaka:
                metadata.SetKey(RequestConstants.MangaBakaKey, externalId);
                break;
            default:
                throw new BadRequestException("Unsupported metadata provider");
        }

        var series = await metadataResolver.ResolveSeriesAsync(Provider.GenericFile, metadata, cancellationToken);
        if (series is null) throw new NotFoundException();

        var contentFormat = series.ContentFormat ?? files
            .Select(f => fileSystem.Path.GetExtension(f.FileName).ContentFormatFromFileExt())
            .FirstOrDefault(f => f != null) ?? ContentFormat.Manga;

        var format = contentFormat is ContentFormat.Manga or ContentFormat.Comic ? Format.Archive : Format.Epub;

        metadata.SetKey(RequestConstants.FormatKey, format);
        metadata.SetKey(RequestConstants.ContentFormatKey, contentFormat);
        metadata.SetKey(RequestConstants.TitleOverride, series.Title);

        var droppedContent = new DroppedContent
        {
            Id = Guid.NewGuid(),
            Title = series.Title,
            Summary = series.Summary,
            BaseDir = PathHelper.Normalize(baseDir.Trim()),
            CoverUrl = series.CoverUrl,
            Metadata = metadata,
        };

        droppedContent.Files = await SaveDroppedFiles(droppedContent.Id.ToString(), files, contentFormat,
            parseMarkers: kind != MetadataKind.Book, cancellationToken);

        return await SaveDroppedContent(droppedContent, start, cancellationToken);
    }

    public async Task Start(Guid droppedContentId, IReadOnlyList<UpdateDownloadFileMarkersDto> files, CancellationToken cancellationToken)
    {
        var droppedContent = await unitOfWork.DroppedContentRepository.GetById(droppedContentId, cancellationToken);
        if (droppedContent is null) throw new NotFoundException();
        if (!droppedContent.AwaitingStart) throw new BadRequestException("This upload has already been started");

        var filesByPath = droppedContent.Files.ToDictionary(f => f.FullPath);
        foreach (var update in files)
        {
            if (!filesByPath.TryGetValue(update.Path, out var file))
                throw new BadRequestException($"{update.Path} is not part of this upload");

            file.VolumeMarker = update.VolumeMarker?.Trim() ?? string.Empty;
            file.ChapterMarker = update.ChapterMarker?.Trim() ?? string.Empty;
        }

        droppedContent.AwaitingStart = false;
        unitOfWork.DroppedContentRepository.Update(droppedContent);
        await unitOfWork.CommitAsync(cancellationToken);

        await StartDroppedContent(droppedContent);
    }

    public async Task Cancel(Guid droppedContentId, CancellationToken cancellationToken)
    {
        var droppedContent = await unitOfWork.DroppedContentRepository.GetById(droppedContentId, cancellationToken);
        if (droppedContent is not { AwaitingStart: true }) return;

        await DeleteDownloadDirectory(new DroppedContentAdaptor(droppedContent), cancellationToken);
        await unitOfWork.DroppedContentRepository.DeleteById(droppedContentId, cancellationToken);

        logger.LogDebug("Removed staged upload {Id} for {Title}", droppedContentId, droppedContent.Title);
    }

    private async Task<List<DownloadFile>> SaveDroppedFiles(string directoryName, IList<UploadFile> files,
        ContentFormat contentFormat, bool parseMarkers, CancellationToken cancellationToken)
    {
        var downloadDir = await settingsService.GetSettingAsync(ServerSettingKeys.DownloadDir, cancellationToken);
        var downloadDirectory = fileSystem.Path.Join(downloadDir, directoryName);
        if (!fileSystem.Directory.Exists(downloadDirectory))
        {
            fileSystem.Directory.CreateDirectory(downloadDirectory);
        }

        List<DownloadFile> downloadFiles = [];
        foreach (var file in files)
        {
            if (file.Length == 0) continue;

            var safeFileName = fileSystem.Path.GetFileName(file.FileName);
            var destinationPath = fileSystem.Path.Combine(downloadDirectory, safeFileName);

            await using (var targetStream = fileSystem.File.Create(destinationPath))
            {
                await file.Content.CopyToAsync(targetStream, cancellationToken);
            }

            var content = parseMarkers ? scannerService.ParseContent(destinationPath, contentFormat) : null;

            downloadFiles.Add(new DownloadFile
            {
                FileName = safeFileName,
                FullPath = safeFileName,
                FileSize = fileSystem.FileInfo.New(destinationPath).Length,
                VolumeMarker = content?.Volume ?? string.Empty,
                ChapterMarker = content?.Chapter ?? string.Empty,
                Selected = true,
            });
        }

        return downloadFiles;
    }

    private async Task<StagedUploadDto?> SaveDroppedContent(DroppedContent droppedContent, bool start, CancellationToken cancellationToken)
    {
        droppedContent.AwaitingStart = !start;

        unitOfWork.DroppedContentRepository.Add(droppedContent);
        await unitOfWork.CommitAsync(cancellationToken);

        if (start)
        {
            await StartDroppedContent(droppedContent);
            return null;
        }

        BackgroundJob.Schedule<IUploadService>(s => s.Cancel(droppedContent.Id, CancellationToken.None), StagedUploadLifetime);

        return await ToStagedUpload(droppedContent, cancellationToken);
    }

    private async Task StartDroppedContent(DroppedContent droppedContent)
    {
        await acquisitionTracker.Started(new AcquiredRelease
        {
            // Shared, so the import can find its release back
            Id = droppedContent.Id,
            MonitoredSeriesId = droppedContent.MonitoredSeriesId,
            Provider = Provider.GenericFile,
            ReleaseId = droppedContent.Id.ToString(),
            ExternalId = droppedContent.Id.ToString(),
            Title = droppedContent.Title,
            Origin = AcquisitionOrigin.Manual,
            State = AcquisitionState.Pending,
        }, droppedContent.Files.ToTrackedFiles(false));

        await messageService.AddContent(new DroppedContentAdaptor(droppedContent).DownloadInfo);

        BackgroundJob.Enqueue<IUploadService>(s => s.Cleanup(droppedContent.Id, CancellationToken.None));
    }

    private async Task<StagedUploadDto> ToStagedUpload(DroppedContent droppedContent, CancellationToken cancellationToken)
    {
        var series = await metadataResolver.ResolveSeriesAsync(Provider.GenericFile, droppedContent.Metadata, cancellationToken);
        var books = series?.Chapters ?? [];

        return new StagedUploadDto
        {
            Id = droppedContent.Id,
            Files = droppedContent.Files.Select(file =>
            {
                var match = parserService.FindMatch(books, RawFileCleanupService.ResolveMarkers(file));

                return new StagedUploadFileDto
                {
                    Path = file.FullPath,
                    FileName = file.FileName,
                    FileSize = file.FileSize,
                    VolumeMarker = parserService.EmptyIfLooseLeafVolume(file.VolumeMarker),
                    ChapterMarker = parserService.EmptyIfDefaultChapter(file.ChapterMarker),
                    MatchedBookIndex = match == null ? null : books.IndexOf(match),
                };
            }).ToList(),
            Books = books.Select(b => new StagedUploadBookDto
            {
                VolumeMarker = parserService.EmptyIfLooseLeafVolume(b.VolumeMarker),
                ChapterMarker = parserService.EmptyIfDefaultChapter(b.ChapterMarker),
                Title = b.Title,
            }).ToList(),
        };
    }

    private async Task DeleteDownloadDirectory(DroppedContentAdaptor adaptor, CancellationToken cancellationToken)
    {
        var downloadDir = await settingsService.GetSettingAsync(ServerSettingKeys.DownloadDir, cancellationToken);
        var downloadDirectory = fileSystem.Path.Join(downloadDir, adaptor.DownloadDir);
        if (fileSystem.Directory.Exists(downloadDirectory))
        {
            fileSystem.Directory.Delete(downloadDirectory, true);
        }
    }

    public async Task RemoveInterrupted(CancellationToken cancellationToken)
    {
        var interrupted = (await unitOfWork.DroppedContentRepository.GetAll(cancellationToken))
            .Where(c => !c.AwaitingStart)
            .ToList();

        foreach (var droppedContent in interrupted)
        {
            logger.LogWarning("Removing upload for {Title}, it was interrupted by a restart", droppedContent.Title);
            await Remove(new DroppedContentAdaptor(droppedContent), droppedContent.Id);
        }
    }

    private async Task Remove(DroppedContentAdaptor adaptor, Guid droppedContentId)
    {
        try
        {
            await DeleteDownloadDirectory(adaptor, CancellationToken.None);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to remove the uploaded files for {Title}", adaptor.Title);
        }

        await unitOfWork.DroppedContentRepository.DeleteById(droppedContentId, CancellationToken.None);
        await messageService.DeleteContent(adaptor.Id);
    }

    public async Task Cleanup(Guid droppedContentId, CancellationToken cancellationToken)
    {
        var droppedContent = await unitOfWork.DroppedContentRepository.GetById(droppedContentId, cancellationToken);
        if (droppedContent is null or { AwaitingStart: true }) return;

        var adaptor = new DroppedContentAdaptor(droppedContent);

        var sw = Stopwatch.StartNew();

        string? error = null;
        try
        {
            await cleanupService.CleanupAsync(adaptor, cancellationToken);
        }
        catch (Exception ex)
        {
            error = ex.Message;

            // Keep it when shutting down, the job may be picked up again
            if (!cancellationToken.IsCancellationRequested)
            {
                connectionService.CommunicateDownloadFailure(adaptor.DownloadInfo, ex);
            }

            throw;
        }
        finally
        {
            var imported = await unitOfWork.DroppedContentRepository.GetById(droppedContentId, CancellationToken.None) ?? droppedContent;

            await acquisitionTracker.Finished(
                new AcquisitionTarget(droppedContentId, Provider.GenericFile, droppedContentId.ToString()),
                imported.Files.ToTrackedFiles(true), error);

            // Also after a failure, otherwise it blocks new uploads for the series
            if (error == null || !cancellationToken.IsCancellationRequested)
            {
                await Remove(adaptor, droppedContentId);
            }
        }

        logger.LogInformation("Imported {FileCount} for {SeriesName} in {Time}",
            droppedContent.Files.Count, adaptor.Title, sw.Elapsed.ToReadableString());

        connectionService.CommunicateDownloadFinished(adaptor.DownloadInfo);

        if (droppedContent.MonitoredSeriesId is { } monitoredSeriesId)
        {
            BackgroundJob.Enqueue<IMonitoredSeriesService>(s
                => s.EnrichWithMetadata(monitoredSeriesId, CancellationToken.None));
        }
    }
}
