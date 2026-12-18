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
    [FromKeyedServices(ICleanupService.RawFileCleanupServiceKey)] ICleanupService cleanupService
) : IUploadService
{
    public async Task UploadForMonitoredSeries(Guid monitoredSeriesId, IList<UploadFile> files, CancellationToken cancellationToken)
    {
        if (files.Count <= 0) throw new BadRequestException("No files uploaded");

        if (await unitOfWork.DroppedContentRepository.ExistsByMonitoredSeriesIdAsync(monitoredSeriesId, cancellationToken))
        {
            throw new BadRequestException("A dropped content import for this monitored series is already running. Please wait");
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
            Files = await SaveDroppedFiles(monitoredSeriesId.ToString(), files, monitoredSeries.ContentFormat, cancellationToken),
        };

        await StartDroppedContent(droppedContent, cancellationToken);
    }

    public async Task UploadForExternalId(MetadataProvider provider, string externalId, string baseDir, IList<UploadFile> files, CancellationToken cancellationToken)
    {
        if (files.Count <= 0 || string.IsNullOrWhiteSpace(externalId) || string.IsNullOrEmpty(baseDir))
            throw new BadRequestException("Files, an external id and a base directory are required");

        if (PathHelper.ContainsTraversal(baseDir))
            throw new BadRequestException("Invalid base directory");

        var metadata = new MetadataBag();
        switch (provider)
        {
            case MetadataProvider.Hardcover:
                metadata.SetKey(RequestConstants.HardcoverSeriesIdKey, externalId);
                break;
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

        droppedContent.Files = await SaveDroppedFiles(droppedContent.Id.ToString(), files, contentFormat, cancellationToken);

        await StartDroppedContent(droppedContent, cancellationToken);
    }

    private async Task<List<DownloadFile>> SaveDroppedFiles(string directoryName, IList<UploadFile> files,
        ContentFormat contentFormat, CancellationToken cancellationToken)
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

            var content = scannerService.ParseContent(destinationPath, contentFormat);

            downloadFiles.Add(new DownloadFile
            {
                FileName = safeFileName,
                FullPath = safeFileName,
                FileSize = fileSystem.FileInfo.New(destinationPath).Length,
                VolumeMarker = content.Volume,
                ChapterMarker = content.Chapter,
                Selected = true,
            });
        }

        return downloadFiles;
    }

    private async Task StartDroppedContent(DroppedContent droppedContent, CancellationToken cancellationToken)
    {
        unitOfWork.DroppedContentRepository.Add(droppedContent);
        await unitOfWork.CommitAsync(cancellationToken);

        await messageService.AddContent(new DroppedContentAdaptor(droppedContent).DownloadInfo);

        BackgroundJob.Enqueue<IUploadService>(s => s.Cleanup(droppedContent.Id, CancellationToken.None));
    }

    public async Task Cleanup(Guid droppedContentId, CancellationToken cancellationToken)
    {
        var droppedContent = await unitOfWork.DroppedContentRepository.GetById(droppedContentId, cancellationToken);
        if (droppedContent is null) return;

        var downloadDir = await settingsService.GetSettingAsync(ServerSettingKeys.DownloadDir, cancellationToken);

        var adaptor = new DroppedContentAdaptor(droppedContent);

        var sw = Stopwatch.StartNew();

        await cleanupService.CleanupAsync(adaptor, cancellationToken);

        var downloadDirectory = fileSystem.Path.Join(downloadDir, adaptor.DownloadDir);
        if (fileSystem.Directory.Exists(downloadDirectory))
        {
            fileSystem.Directory.Delete(downloadDirectory, true);
        }

        await unitOfWork.DroppedContentRepository.DeleteById(droppedContentId, cancellationToken);

        logger.LogInformation("Imported {FileCount} for {SeriesName} in {Time}",
            droppedContent.Files.Count, adaptor.Title, sw.Elapsed.ToReadableString());

        await messageService.DeleteContent(adaptor.Id);
        connectionService.CommunicateDownloadFinished(adaptor.DownloadInfo);

        if (droppedContent.MonitoredSeriesId is { } monitoredSeriesId)
        {
            BackgroundJob.Enqueue<IMonitoredSeriesService>(s
                => s.EnrichWithMetadata(monitoredSeriesId, CancellationToken.None));
        }
    }
}
