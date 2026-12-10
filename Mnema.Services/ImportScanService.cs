using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Hangfire;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Mnema.API.Content.Scanning;
using Mnema.API.Data;
using Mnema.API.Metrics;
using Mnema.API.Monitoring;
using Mnema.Common;
using Mnema.Common.Exceptions;
using Mnema.Common.Helpers;
using Mnema.Common.Metrics;
using Mnema.Models.DTOs.Content;
using Mnema.Models.DTOs.Scanner;
using Mnema.Models.DTOs.UI;
using Mnema.Models.Entities.Content;
using Mnema.Models.Entities.Scanner;
using Mnema.Models.Enums;

namespace Mnema.Services;

public class ImportScanService(
    ILogger<ImportScanService> logger,
    IUnitOfWork unitOfWork,
    IMonitoredSeriesService monitoredSeriesService,
    IServiceProvider serviceProvider,
    ImportMetrics importMetrics): IImportScanService
{
    public async Task<List<IntegrationType>> GetImportableIntegrations(CancellationToken cancellationToken)
    {
        var configured = await unitOfWork.IntegrationRepository.GetInUseTypesAsync(cancellationToken);

        return configured
            .Where(type => serviceProvider.GetKeyedService<IImportService>(type) != null)
            .ToList();
    }

    public Task<FormDefinition> GetImportForm(IntegrationType type, CancellationToken cancellationToken)
    {
        return ImporterFor(type).GetImportForm(cancellationToken);
    }

    public async Task StartIntegrationImport(IntegrationType type, MetadataBag metadata, CancellationToken cancellationToken)
    {
        await ImporterFor(type).Validate(metadata, cancellationToken);

        BackgroundJob.Enqueue<IImportScanService>(s => s.RunIntegrationImport(type, metadata, CancellationToken.None));
    }

    public Task RunIntegrationImport(IntegrationType type, MetadataBag metadata, CancellationToken cancellationToken)
    {
        return ImporterFor(type).Import(metadata, cancellationToken);
    }

    private IImportService ImporterFor(IntegrationType type)
    {
        return serviceProvider.GetKeyedService<IImportService>(type)
               ?? throw new BadRequestException($"Cannot import from {type}");
    }

    public async Task RejectImport(Guid id, CancellationToken cancellationToken)
    {
        var result = await unitOfWork.ImportScanRepository.GetImportScanResult(id, cancellationToken);
        if (result == null)
        {
            throw new NotFoundException();
        }

        if (result.Status is ImportResultStatus.Imported or ImportResultStatus.Skipped)
        {
            throw new BadRequestException();
        }

        var max = await unitOfWork.ImportScanRepository
            .GetMaxQueuePosition(result.ImportScanId, ImportResultStatus.Rejected, cancellationToken);

        result.Status = ImportResultStatus.Rejected;
        result.QueuePosition = max + 1;
        await unitOfWork.CommitAsync(cancellationToken);
    }

    public async Task SkipImport(Guid id, CancellationToken cancellationToken)
    {
        var result = await unitOfWork.ImportScanRepository.GetImportScanResult(id, cancellationToken);
        if (result == null)
        {
            throw new NotFoundException();
        }

        if (result.Status is ImportResultStatus.Imported or ImportResultStatus.Skipped)
        {
            throw new BadRequestException();
        }

        var max = await unitOfWork.ImportScanRepository
            .GetMaxQueuePosition(result.ImportScanId, ImportResultStatus.Queued, cancellationToken);

        result.QueuePosition = max + 1;
        await unitOfWork.CommitAsync(cancellationToken);
    }

    public async Task RestoreImport(Guid id, CancellationToken cancellationToken)
    {
        var result = await unitOfWork.ImportScanRepository.GetImportScanResult(id, cancellationToken);
        if (result == null)
        {
            throw new NotFoundException();
        }

        if (result.Status != ImportResultStatus.Rejected)
        {
            throw new BadRequestException();
        }

        var max = await unitOfWork.ImportScanRepository
            .GetMaxQueuePosition(result.ImportScanId, ImportResultStatus.Queued, cancellationToken);

        result.Status = ImportResultStatus.Queued;
        result.QueuePosition = max + 1;
        await unitOfWork.CommitAsync(cancellationToken);
    }

    public async Task UpdateImport(Guid id, UpdateImportScanResultDto dto, CancellationToken cancellationToken)
    {
        var result = await unitOfWork.ImportScanRepository.GetImportScanResult(id, cancellationToken);
        if (result == null)
        {
            throw new NotFoundException();
        }

        if (result.Status is ImportResultStatus.Imported or ImportResultStatus.Skipped)
        {
            throw new BadRequestException();
        }

        if (string.IsNullOrEmpty(dto.ParsedSeriesName))
        {
            throw new BadRequestException("Parsed series name is required");
        }

        result.ParsedSeriesName = dto.ParsedSeriesName;
        result.ParsedHardcoverId = dto.ParsedHardcoverId;
        result.ParsedMangaBakaId = dto.ParsedMangaBakaId;
        result.MatchConfidence = dto is { ParsedHardcoverId: <= 0, ParsedMangaBakaId: <= 0 }
            ? ImportMatchConfidence.None
            : ImportMatchConfidence.Exact;

        await unitOfWork.CommitAsync(cancellationToken);
    }

    /// <summary>
    /// The series' directory is not always named after the series, in which case it has to be kept
    /// </summary>
    private static MetadataBag MetadataFor(ImportScanResult result)
    {
        var metadata = new MetadataBag();

        if (!string.IsNullOrWhiteSpace(result.DirectoryName)
            && result.DirectoryName != PathHelper.SanitizeSegment(result.ParsedSeriesName))
        {
            metadata.SetKey(RequestConstants.DirectoryOverwrite, result.DirectoryName);
        }

        return metadata;
    }

    public async Task<ImportAllResultDto> AutoAcceptExactImports(Guid scanId, CancellationToken cancellationToken)
    {
        var ids = await unitOfWork.ImportScanRepository
            .GetResultIds(scanId, ImportResultStatus.Queued, ImportMatchConfidence.Exact, cancellationToken);

        var imported = 0;
        var failed = 0;

        foreach (var id in ids)
        {
            try
            {
                await AutoAcceptImport(id, cancellationToken);
                imported++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Could not import result {Id}", id);
                failed++;
            }
        }

        return new ImportAllResultDto(imported, failed);
    }

    public Task AutoAcceptImport(Guid id, CancellationToken cancellationToken)
    {
        return MnemaMetrics.TimeAsync(() => AutoAcceptImportCore(id, cancellationToken),
            (ex, elapsed) => importMetrics.RecordAccept(ImportMetrics.AcceptAuto, ex, elapsed));
    }

    private async Task AutoAcceptImportCore(Guid id, CancellationToken cancellationToken)
    {
        var result = await unitOfWork.ImportScanRepository.GetImportScanResult(id, cancellationToken);
        if (result == null)
        {
            throw new NotFoundException();
        }

        if (result.Status is ImportResultStatus.Imported or ImportResultStatus.Skipped)
        {
            throw new BadRequestException("Already imported");
        }

        if (string.IsNullOrEmpty(result.DirectoryName))
        {
            throw new BadRequestException("The directory of this series is unknown, import it manually");
        }

        if (string.IsNullOrEmpty(result.ParsedSeriesName))
        {
            throw new BadRequestException("Parsed series name is required");
        }

        if (result is { ParsedHardcoverId: <= 0, ParsedMangaBakaId: <= 0 })
        {
            throw new BadRequestException("Parsed Hardcover or MangaBaka id is required");
        }

        var monitoredSeriesId = await monitoredSeriesService.CreateMonitoredSeries(new CreateOrUpdateMonitoredSeriesDto
        {
            Title = result.ParsedSeriesName,
            ValidTitles = [result.ParsedSeriesName],
            Provider = Provider.Nyaa,
            BaseDir = result.BaseDir,
            ContentFormat = result.Metadata.GetKey(ImportResultKeys.ContentFormat) ?? ContentFormat.Manga,
            Format = result.Metadata.GetKey(ImportResultKeys.Format) ?? Format.Archive,
            HardcoverId = result.ParsedHardcoverId > 0 ? result.ParsedHardcoverId.ToString() : string.Empty,
            MangaBakaId = result.ParsedMangaBakaId > 0 ? result.ParsedMangaBakaId.ToString() : string.Empty,
            ExternalId = string.Empty,
            TitleOverride = result.ParsedSeriesName,
            Metadata = MetadataFor(result),
        }, cancellationToken);

        var max = await unitOfWork.ImportScanRepository
            .GetMaxQueuePosition(result.ImportScanId, ImportResultStatus.Imported, cancellationToken);

        result.QueuePosition = max + 1;
        result.Status = ImportResultStatus.Imported;
        result.MonitoredSeriesId = monitoredSeriesId;
        await unitOfWork.CommitAsync(cancellationToken);
    }

    public Task AcceptImport(Guid id, CreateOrUpdateMonitoredSeriesDto dto, CancellationToken cancellationToken)
    {
        return MnemaMetrics.TimeAsync(() => AcceptImportCore(id, dto, cancellationToken),
            (ex, elapsed) => importMetrics.RecordAccept(ImportMetrics.AcceptManual, ex, elapsed));
    }

    private async Task AcceptImportCore(Guid id, CreateOrUpdateMonitoredSeriesDto dto, CancellationToken cancellationToken)
    {
        var result = await unitOfWork.ImportScanRepository.GetImportScanResult(id, cancellationToken);
        if (result == null)
        {
            throw new NotFoundException();
        }

        if (result.Status is ImportResultStatus.Imported or ImportResultStatus.Skipped)
        {
            throw new BadRequestException();
        }

        var monitoredSeriesId = await monitoredSeriesService.CreateMonitoredSeries(dto, cancellationToken);

        var max = await unitOfWork.ImportScanRepository
            .GetMaxQueuePosition(result.ImportScanId, ImportResultStatus.Imported, cancellationToken);

        result.QueuePosition = max + 1;
        result.Status = ImportResultStatus.Imported;
        result.MonitoredSeriesId = monitoredSeriesId;
        await unitOfWork.CommitAsync(cancellationToken);
    }
}
