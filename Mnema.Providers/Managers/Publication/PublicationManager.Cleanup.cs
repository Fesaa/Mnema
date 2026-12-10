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
using Mnema.API.Monitoring;
using Mnema.API.Notifications;
using Mnema.Common.Extensions;
using Mnema.Models.DTOs.Content;

namespace Mnema.Providers.Managers.Publication;

internal partial class PublicationManager
{
    private async Task CleanupAfterDownload(IPublication publication, bool skipSaving)
    {
        using var scope = _scopeFactory.CreateScope();
        var messageService = scope.ServiceProvider.GetRequiredService<IMessageService>();
        var monitoredSeriesService = scope.ServiceProvider.GetRequiredService<IMonitoredSeriesService>();
        var cleanupService = scope.ServiceProvider.GetRequiredService<ICleanupService>();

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

            var monitoredSeriesId = publication.Request.Metadata.GetKey(RequestConstants.MonitoredSeriesId);
            if (monitoredSeriesId != null)
            {
                BackgroundJob.Enqueue(() =>
                    monitoredSeriesService.EnrichWithMetadata(monitoredSeriesId.Value, CancellationToken.None));
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "An exception occured while cleaning up download for {Id} - {Title}", publication.Id,
                publication.Title);
        }
        finally
        {
            await messageService.DeleteContent(publication.Id);
            await publication.DisposeAsync();
        }
    }

    private Task DeleteFiles(IPublication publication)
    {
        var directory = publication.DownloadDir.Trim();
        if (string.IsNullOrWhiteSpace(directory))
        {
            _logger.LogError("Download directory of {Id} - {Title} was empty, not deleting any files", publication.Id,
                publication.Title);
            return Task.CompletedTask;
        }

        var sw = Stopwatch.StartNew();

        directory = Path.Join(_configuration.DownloadDir, directory);
        if (string.IsNullOrEmpty(directory) || !_fileSystem.Directory.Exists(directory))
        {
            _logger.LogDebug("Directory to cleanup does not exist: {Directory}", directory);
            return Task.CompletedTask;
        }

        _fileSystem.Directory.Delete(directory, true);

        _logger.LogTrace("Finished removing files in {Directory} in {Elapsed}", directory, sw.Elapsed.ToReadableString());

        return Task.CompletedTask;
    }
}
