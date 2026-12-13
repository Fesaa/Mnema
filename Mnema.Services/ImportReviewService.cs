using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Mnema.API.Content.Scanning;
using Mnema.API.Data;
using Mnema.API.Metrics;
using Mnema.API.Monitoring;
using Mnema.Common;
using Mnema.Common.Exceptions;
using Mnema.Common.Helpers;
using Mnema.Models.DTOs.Content;
using Mnema.Models.DTOs.Scanner;
using Mnema.Models.Entities.Scanner;
using Mnema.Models.Enums;

namespace Mnema.Services;

public class ImportReviewService(
    ILogger<ImportReviewService> logger,
    IUnitOfWork unitOfWork,
    IMonitoredSeriesService monitoredSeriesService,
    ImportMetrics importMetrics): IImportReviewService
{
    public async Task RejectImport(Guid id, CancellationToken cancellationToken)
    {
        var result = await unitOfWork.ImportRunRepository.GetImportCandidate(id, cancellationToken);
        if (result == null)
        {
            throw new NotFoundException();
        }

        if (result.Status is ImportCandidateStatus.Imported or ImportCandidateStatus.Skipped)
        {
            throw new BadRequestException();
        }

        result.Status = ImportCandidateStatus.Rejected;
        result.FailureReason = null;
        await unitOfWork.CommitAsync(cancellationToken);
    }

    public async Task RestoreImport(Guid id, CancellationToken cancellationToken)
    {
        var result = await unitOfWork.ImportRunRepository.GetImportCandidate(id, cancellationToken);
        if (result == null)
        {
            throw new NotFoundException();
        }

        if (result.Status != ImportCandidateStatus.Rejected)
        {
            throw new BadRequestException();
        }

        result.Status = ImportCandidateStatus.Queued;
        result.FailureReason = null;
        await unitOfWork.CommitAsync(cancellationToken);
    }

    public async Task UpdateImport(Guid id, UpdateImportCandidateDto dto, CancellationToken cancellationToken)
    {
        var result = await unitOfWork.ImportRunRepository.GetImportCandidate(id, cancellationToken);
        if (result == null)
        {
            throw new NotFoundException();
        }

        if (result.Status is ImportCandidateStatus.Imported or ImportCandidateStatus.Skipped)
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
        result.FailureReason = null;

        await unitOfWork.CommitAsync(cancellationToken);
    }

    /// <summary>
    /// The series' directory is not always named after the series, in which case it has to be kept
    /// </summary>
    private static MetadataBag MetadataFor(ImportCandidate result)
    {
        var metadata = new MetadataBag();

        if (!string.IsNullOrWhiteSpace(result.DirectoryName)
            && result.DirectoryName != PathHelper.SanitizeSegment(result.ParsedSeriesName))
        {
            metadata.SetKey(RequestConstants.DirectoryOverwrite, result.DirectoryName);
        }

        return metadata;
    }

    public async Task<BulkImportOutcomeDto> AutoAcceptExactImports(Guid scanId, CancellationToken cancellationToken)
    {
        var ids = await unitOfWork.ImportRunRepository
            .GetResultIds(scanId, ImportCandidateStatus.Queued, ImportMatchConfidence.Exact, cancellationToken);

        return await AutoAcceptImports(ids, cancellationToken);
    }

    public async Task<BulkImportOutcomeDto> RejectImports(IEnumerable<Guid> ids, CancellationToken cancellationToken)
    {
        var requested = ids.Distinct().ToList();
        var rejected = await unitOfWork.ImportRunRepository.RejectResults(requested, cancellationToken);

        return new BulkImportOutcomeDto(rejected, requested.Count - rejected, []);
    }

    public async Task<BulkImportOutcomeDto> AutoAcceptImports(IEnumerable<Guid> ids, CancellationToken cancellationToken)
    {
        var outcomes = await Import(ids.Distinct().ToList(), null, cancellationToken);

        return BulkImportOutcomeDto.From(outcomes);
    }

    public async Task<ImportOutcome> AutoAcceptImport(Guid id, CancellationToken cancellationToken)
    {
        return (await Import([id], null, cancellationToken))[0];
    }

    public async Task<ImportOutcome> AcceptImport(Guid id, CreateOrUpdateMonitoredSeriesDto dto, CancellationToken cancellationToken)
    {
        return (await Import([id], dto, cancellationToken))[0];
    }

    private async Task<List<ImportOutcome>> Import(IReadOnlyList<Guid> ids, CreateOrUpdateMonitoredSeriesDto? manual, CancellationToken cancellationToken)
    {
        if (ids.Count == 0) return [];

        var candidates = (await unitOfWork.ImportRunRepository.GetImportCandidates(ids, cancellationToken))
            .ToDictionary(c => c.Id);

        var outcomes = new Dictionary<Guid, ImportOutcome>();
        var toCreate = new List<(ImportCandidate Candidate, CreateOrUpdateMonitoredSeriesDto Dto)>();

        foreach (var id in ids)
        {
            if (!candidates.TryGetValue(id, out var candidate))
            {
                outcomes[id] = ImportOutcome.Failure(id, ImportFailureReason.NotFound);
                continue;
            }

            if (candidate.Status is ImportCandidateStatus.Imported or ImportCandidateStatus.Skipped)
            {
                outcomes[id] = ImportOutcome.Failure(id, ImportFailureReason.AlreadyHandled);
                continue;
            }

            var problem = manual == null ? AutoAcceptProblem(candidate) : null;
            if (problem != null)
            {
                outcomes[id] = Taint(candidate, problem.Value);
                continue;
            }

            toCreate.Add((candidate, manual ?? AutoAcceptDto(candidate)));
        }

        if (toCreate.Count > 0)
        {
            var created = await monitoredSeriesService.CreateMonitoredSeries([.. toCreate.Select(c => c.Dto)], cancellationToken);

            for (var i = 0; i < toCreate.Count; i++)
            {
                var candidate = toCreate[i].Candidate;

                if (created[i].Id is { } monitoredSeriesId)
                {
                    candidate.Status = ImportCandidateStatus.Imported;
                    candidate.MonitoredSeriesId = monitoredSeriesId;
                    candidate.FailureReason = null;
                    outcomes[candidate.Id] = ImportOutcome.Success(candidate.Id, monitoredSeriesId);
                    continue;
                }

                outcomes[candidate.Id] = Taint(candidate, created[i].Failure switch
                {
                    CreateMonitoredSeriesFailure.Duplicate => ImportFailureReason.AlreadyMonitored,
                    CreateMonitoredSeriesFailure.InvalidMetadata => ImportFailureReason.InvalidMetadata,
                    _ => ImportFailureReason.Unexpected,
                });
            }
        }

        await unitOfWork.CommitAsync(cancellationToken);

        var ordered = ids.Select(id => outcomes[id]).ToList();

        foreach (var failure in ordered.Where(o => !o.Succeeded))
        {
            logger.LogWarning("Could not import candidate {Id}: {Reason}", failure.Id, failure.FailureReason);
        }

        return ordered;
    }

    private static ImportOutcome Taint(ImportCandidate candidate, ImportFailureReason reason)
    {
        candidate.FailureReason = reason;

        return ImportOutcome.Failure(candidate.Id, reason);
    }

    private static ImportFailureReason? AutoAcceptProblem(ImportCandidate result)
    {
        if (string.IsNullOrEmpty(result.DirectoryName))
            return ImportFailureReason.UnknownDirectory;

        if (string.IsNullOrEmpty(result.ParsedSeriesName))
            return ImportFailureReason.MissingSeriesName;

        if (result is { ParsedHardcoverId: <= 0, ParsedMangaBakaId: <= 0 })
            return ImportFailureReason.MissingProviderId;

        return null;
    }

    private static CreateOrUpdateMonitoredSeriesDto AutoAcceptDto(ImportCandidate result)
    {
        return new CreateOrUpdateMonitoredSeriesDto
        {
            Title = result.ParsedSeriesName,
            ValidTitles = [result.ParsedSeriesName],
            Provider = Provider.Nyaa,
            BaseDir = result.BaseDir,
            ContentFormat = result.Metadata.GetKey(ImportCandidateKeys.ContentFormat) ?? ContentFormat.Manga,
            Format = result.Metadata.GetKey(ImportCandidateKeys.Format) ?? Format.Archive,
            HardcoverId = result.ParsedHardcoverId > 0 ? result.ParsedHardcoverId.ToString() : string.Empty,
            MangaBakaId = result.ParsedMangaBakaId > 0 ? result.ParsedMangaBakaId.ToString() : string.Empty,
            ExternalId = string.Empty,
            TitleOverride = result.ParsedSeriesName,
            Metadata = MetadataFor(result),
        };
    }
}
