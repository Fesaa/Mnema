using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Hangfire;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Mnema.API.Content.Downloads;
using Mnema.API.Content.Publication;
using Mnema.API.Content.Releases;
using Mnema.API.Monitoring;
using Mnema.API.Notifications;
using Mnema.Common.Extensions;
using Mnema.Models.DTOs.Content;
using System.Linq;

namespace Mnema.Providers.Managers.Publication;

internal partial class PublicationManager
{
    private async Task CleanupAfterDownload(IPublication publication, bool skipSaving)
    {
        using var scope = _scopeFactory.CreateScope();
        var messageService = scope.ServiceProvider.GetRequiredService<IMessageService>();
        var monitoredSeriesService = scope.ServiceProvider.GetRequiredService<IMonitoredSeriesService>();
        var cleanupService = scope.ServiceProvider.GetRequiredService<ICleanupService>();
        string? error = null;
        var monitoredSeriesId = publication.Request.Metadata.GetKey(RequestConstants.MonitoredSeriesId);

        try
        {
            if (publication.State != ContentState.Cancel)
            {
                if (!skipSaving)
                {
                    await cleanupService.CleanupAsync(publication, CancellationToken.None);
                }

                await DeleteFiles(publication);
            }
        }
        catch (Exception ex)
        {
            error = ex.Message;
            _logger.LogError(ex, "An exception occured while cleaning up download for {Id} - {Title}", publication.Id,
                publication.Title);
        }
        finally
        {
            await TrackOutcome(publication, skipSaving, error);
            await messageService.DeleteContent(publication.Id);
            await publication.DisposeAsync();
        }

        // After the files are recorded, as the refresh links the chapters to them
        if (error == null && monitoredSeriesId != null)
        {
            BackgroundJob.Enqueue(() =>
                monitoredSeriesService.EnrichWithMetadata(monitoredSeriesId.Value, CancellationToken.None));
        }
    }

    private Task TrackOutcome(IPublication publication, bool skipSaving, string? error)
    {
        if (publication is not Publication p)
            return Task.CompletedTask;

        var target = new AcquisitionTarget(p.Request.AcquiredReleaseId, p.Request.Provider, p.Request.Id);

        if (p.FailureReason != null)
            return _acquisitionTracker.Failed(target, p.FailureReason);

        if (p.State == ContentState.Cancel)
            return _acquisitionTracker.Cancelled(target, "Every chapter is already in the library, or not monitored");

        // An error after skipping is about removing the partial download
        if (skipSaving)
            return _acquisitionTracker.Cancelled(target, "Cancelled before the download finished");

        var removedPaths = p.TrackedFiles.IsEmpty ? [] : p.ToRemovePaths.Select(_configuration.UserPath).ToList();

        return _acquisitionTracker.Finished(target, p.TrackedFiles.ToList(), error, removedPaths);
    }

    private Task DeleteFiles(IPublication publication)
    {
        if (publication is not Publication p)
            return Task.CompletedTask;

        // Chapters are staged in a directory unique to the publication, so everything in here is ours to remove
        var directory = p.StagingRoot;
        if (!_fileSystem.Directory.Exists(directory))
        {
            _logger.LogDebug("Directory to cleanup does not exist: {Directory}", directory);
            return Task.CompletedTask;
        }

        var sw = Stopwatch.StartNew();
        _fileSystem.Directory.Delete(directory, true);

        _logger.LogTrace("Finished removing files in {Directory} in {Elapsed}", directory, sw.Elapsed.ToReadableString());

        return Task.CompletedTask;
    }
}
