using System;
using System.Collections.Generic;
using System.Diagnostics;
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

        result.Status = ImportResultStatus.Rejected;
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

        result.LastModifiedUtc = DateTime.UtcNow;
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

        result.Status = ImportResultStatus.Queued;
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

        var result = await AutoAcceptImports(ids, cancellationToken);

        return new ImportAllResultDto(result.Succeeded, result.Failed);
    }

    public async Task<BulkImportResultDto> RejectImports(IEnumerable<Guid> ids, CancellationToken cancellationToken)
    {
        var requested = ids.Distinct().ToList();
        var rejected = await unitOfWork.ImportScanRepository.RejectResults(requested, cancellationToken);

        return new BulkImportResultDto(rejected, requested.Count - rejected);
    }

    public async Task<BulkImportResultDto> SkipImports(IEnumerable<Guid> ids, CancellationToken cancellationToken)
    {
        var requested = ids.Distinct().ToList();
        var skipped = await unitOfWork.ImportScanRepository.SkipResults(requested, cancellationToken);

        return new BulkImportResultDto(skipped, requested.Count - skipped);
    }

    public async Task<BulkImportResultDto> AutoAcceptImports(IEnumerable<Guid> ids, CancellationToken cancellationToken)
    {
        var requested = ids.Distinct().ToList();
        var failures = await AutoAcceptCore(requested, cancellationToken);

        foreach (var (id, exception) in failures)
        {
            logger.LogWarning(exception, "Could not import result {Id}", id);
        }

        return new BulkImportResultDto(requested.Count - failures.Count, failures.Count);
    }

    public async Task AutoAcceptImport(Guid id, CancellationToken cancellationToken)
    {
        var failures = await AutoAcceptCore([id], cancellationToken);

        if (failures.TryGetValue(id, out var exception))
        {
            throw exception;
        }
    }

    private async Task<Dictionary<Guid, Exception>> AutoAcceptCore(IReadOnlyList<Guid> ids, CancellationToken cancellationToken)
    {
        var started = Stopwatch.GetTimestamp();
        var failures = new Dictionary<Guid, Exception>();
        if (ids.Count == 0) return failures;

        var results = (await unitOfWork.ImportScanRepository.GetImportScanResults(ids, cancellationToken))
            .ToDictionary(r => r.Id);

        var accepted = new List<ImportScanResult>();
        foreach (var id in ids)
        {
            if (!results.TryGetValue(id, out var result))
            {
                failures[id] = new NotFoundException();
                continue;
            }

            var problem = AutoAcceptProblem(result);
            if (problem != null)
            {
                failures[id] = new BadRequestException(problem);
                continue;
            }

            accepted.Add(result);
        }

        if (accepted.Count > 0)
        {
            var createdIds = await monitoredSeriesService.CreateMonitoredSeries( [.. accepted.Select(AutoAcceptDto)], cancellationToken);

            for (var i = 0; i < accepted.Count; i++)
            {
                var result = accepted[i];
                if (createdIds[i] is not { } monitoredSeriesId)
                {
                    failures[result.Id] = new BadRequestException("This series could not be created, it may already be monitored");
                    continue;
                }

                result.Status = ImportResultStatus.Imported;
                result.MonitoredSeriesId = monitoredSeriesId;
            }

            await unitOfWork.CommitAsync(cancellationToken);
        }

        return failures;
    }

    private static string? AutoAcceptProblem(ImportScanResult result)
    {
        if (result.Status is ImportResultStatus.Imported or ImportResultStatus.Skipped)
            return "Already imported";

        if (string.IsNullOrEmpty(result.DirectoryName))
            return "The directory of this series is unknown, import it manually";

        if (string.IsNullOrEmpty(result.ParsedSeriesName))
            return "Parsed series name is required";

        if (result is { ParsedHardcoverId: <= 0, ParsedMangaBakaId: <= 0 })
            return "Parsed Hardcover or MangaBaka id is required";

        return null;
    }

    private static CreateOrUpdateMonitoredSeriesDto AutoAcceptDto(ImportScanResult result)
    {
        return new CreateOrUpdateMonitoredSeriesDto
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
        };
    }

    public async Task AcceptImport(Guid id, CreateOrUpdateMonitoredSeriesDto dto, CancellationToken cancellationToken)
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

        result.Status = ImportResultStatus.Imported;
        result.MonitoredSeriesId = monitoredSeriesId;
        await unitOfWork.CommitAsync(cancellationToken);
    }
}
