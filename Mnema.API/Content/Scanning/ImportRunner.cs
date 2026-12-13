using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Mnema.API.Data;
using Mnema.API.Metadata;
using Mnema.API.Metrics;
using Mnema.API.Monitoring;
using Mnema.API.Notifications;
using Mnema.Common.Extensions;
using Mnema.Models.Entities.Scanner;
using Mnema.Models.Enums;

namespace Mnema.API.Content.Scanning;

public readonly record struct ImportRunEntry<TItem>(TItem Item, int? Total = null);

public abstract class ImportRunner<TItem, TContext>(
    ILogger logger,
    IUnitOfWork unitOfWork,
    IMessageService messageService,
    IMangabakaMetadataService mangabakaMetadataService,
    ImportMetrics importMetrics)
{
    protected ILogger Logger { get; } = logger;
    protected IUnitOfWork UnitOfWork { get; } = unitOfWork;
    protected IMessageService MessageService { get; } = messageService;
    protected IMangabakaMetadataService MangaBakaMetadataService { get; } = mangabakaMetadataService;

    /// <summary>
    /// Amount of items between saving progress
    /// </summary>
    protected abstract int CommitEvery { get; }

    /// <summary>
    /// Whether a scan of this source is already unfinished, in which case no new one is started
    /// </summary>
    protected abstract Task<bool> HasUnfinishedScan(TContext context, CancellationToken cancellationToken);

    protected abstract void ConfigureScan(TContext context, ImportRun scan);

    protected abstract IAsyncEnumerable<ImportRunEntry<TItem>> Enumerate(TContext context, ImportRun scan,
        CancellationToken cancellationToken);

    protected abstract Task Process(TContext context, ImportRun scan, TItem item, ExternalIdLookup known, CancellationToken cancellationToken);

    protected abstract ImportRunError ErrorFor(TItem item, Exception exception);
    protected abstract ImportRunError FailureFor(TContext context, Exception exception);

    protected async Task RunScan(TContext context, CancellationToken cancellationToken)
    {
        if (await HasUnfinishedScan(context, cancellationToken))
        {
            Logger.LogWarning("Import scan already in progress. Not processing further");
            return;
        }

        var scan = new ImportRun
        {
            Status = ImportRunStatus.Started,
            Results = [],
            ImportRunErrors = [],
            StartedUtc = DateTime.UtcNow,
        };

        ConfigureScan(context, scan);

        UnitOfWork.ImportRunRepository.Add(scan);
        await UnitOfWork.CommitAsync(cancellationToken);
        await MessageService.ScanUpdated(scan.Id, scan.Status);

        var started = Stopwatch.GetTimestamp();

        try
        {
            var known = await UnitOfWork.MonitoredSeriesRepository.GetExternalIdLookup(cancellationToken);

            await ProcessEntries(context, scan, known, cancellationToken);

            scan.Status = ImportRunStatus.Finished;
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Import scan {ScanId} failed", scan.Id);
            scan.ImportRunErrors.Add(FailureFor(context, ex));
            scan.Status = ImportRunStatus.Failed;
        }
        finally
        {
            scan.FinishedUtc = DateTime.UtcNow;

            if (scan.Status is not ImportRunStatus.Finished)
                scan.Status = ImportRunStatus.Failed;

            try
            {
                // Don't pass cancellationToken in case the exception is a cancellation
                await UnitOfWork.CommitAsync(CancellationToken.None);
            }
            catch (Exception ex)
            {
                Logger.LogError(ex, "Failed to save the final state of import scan {ScanId}", scan.Id);
                await UnitOfWork.ImportRunRepository.MarkFailed(scan.Id, CancellationToken.None);
            }

            importMetrics.RecordRun(scan, Stopwatch.GetElapsedTime(started));

            await MessageService.ScanUpdated(scan.Id, scan.Status);
        }
    }

    private async Task ProcessEntries(TContext context, ImportRun scan, ExternalIdLookup known, CancellationToken cancellationToken)
    {
        var idx = 0;
        int? total = null;

        await foreach (var entry in Enumerate(context, scan, cancellationToken))
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (total == null && entry.Total != null)
            {
                total = entry.Total;
                scan.Metadata.SetKey(ImportRunKeys.TotalSeries, total.Value);

                await UnitOfWork.CommitAsync(cancellationToken);
                await MessageService.ScanUpdated(scan.Id, scan.Status, 0, total);
            }

            try
            {
                await Process(context, scan, entry.Item, known, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                var error = ErrorFor(entry.Item, ex);
                scan.ImportRunErrors.Add(error);

                Logger.LogError(ex, "Failed to process {Reference} of import scan {ScanId}", error.Reference, scan.Id);
            }

            if (++idx % CommitEvery == 0)
            {
                await UnitOfWork.CommitAsync(cancellationToken);
                await MessageService.ScanUpdated(scan.Id, scan.Status, scan.Results.Count + scan.ImportRunErrors.Count, total);
            }
        }

        await UnitOfWork.CommitAsync(cancellationToken);
    }

    protected async Task<int> ResolveMangaBakaId(int mangaBakaId, int? aniListId, string? malId, CancellationToken cancellationToken)
    {
        if (mangaBakaId > 0) return mangaBakaId;

        var found = await MangaBakaMetadataService.FindMangabakaSeries(aniListId, malId, cancellationToken);
        return found ?? mangaBakaId;
    }

    protected static ImportMatchConfidence ConfidenceOf(ImportCandidate result)
    {
        return result is { ParsedMangaBakaId: <= 0, ParsedHardcoverId: <= 0 }
            ? ImportMatchConfidence.None
            : ImportMatchConfidence.Exact;
    }

    protected static void SkipIfMonitored(ImportCandidate result, ExternalIdLookup known)
    {
        Guid monitoredSeriesId;

        if (result.ParsedMangaBakaId > 0 && known.MangaBaka.TryGetValue(result.ParsedMangaBakaId, out var byMangaBaka))
        {
            monitoredSeriesId = byMangaBaka;
        }
        else if (result.ParsedHardcoverId > 0 && known.Hardcover.TryGetValue(result.ParsedHardcoverId, out var byHardcover))
        {
            monitoredSeriesId = byHardcover;
        }
        else if (known.ByTitle.TryGetValue((result.Metadata.GetKey(ImportCandidateKeys.Format) ?? Format.Archive, result.ParsedSeriesName.ToNormalized()), out var byTitle))
        {
            monitoredSeriesId = byTitle;
        }
        else
        {
            return;
        }

        result.Status = ImportCandidateStatus.Skipped;
        result.MonitoredSeriesId = monitoredSeriesId;
    }
}
