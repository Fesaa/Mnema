using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Mnema.API.Connections;
using Mnema.API.Content.Downloads;
using Mnema.API.Data;
using Mnema.API.Metrics;
using Mnema.API.Monitoring;
using Mnema.Common.Extensions;
using Mnema.Models.DTOs.Content;
using Mnema.Models.Entities.Content;

namespace Mnema.Services.Releases;

internal class ReleaseDownloader(
    ILogger<ReleaseDownloader> logger,
    IUnitOfWork unitOfWork,
    IDownloadService downloadService,
    IConnectionService connectionService,
    ReleaseMetrics releaseMetrics)
{

    public async Task<bool> IsDownloading(FeedRelease release)
        => !release.IsGroupedRelease && await downloadService.HasContent(release.Provider, release.ContentId.OrNonEmpty(release.ReleaseId));

    public async Task<bool> Start(FeedRelease release, MonitoredSeriesSlimDto series, bool alreadyStarted,
        List<AcquiredFile>? files, Guid? releaseProfileId, List<string>? upgradePaths, AcquisitionOrigin origin, CancellationToken cancellationToken)
    {
        var downloadId = release.ContentId.OrNonEmpty(release.ReleaseId);
        var acquiredRelease = new AcquiredRelease
        {
            MonitoredSeriesId = series.Id,
            ReleaseProfileId = releaseProfileId,
            Provider = release.Provider,
            ReleaseId = release.ReleaseId,
            ExternalId = downloadId,
            Title = release.ReleaseName.OrNonEmpty(release.ContentName),
            DownloadUrl = release.DownloadUrl,
            ReleaseDate = release.ReleaseDate == default ? null : release.ReleaseDate,
            Origin = origin,
            State = AcquisitionState.Pending,
            Files = files ?? [],
        };

        try
        {
            // Has to exist before the download starts, as the download will update it
            await unitOfWork.AcquiredReleaseRepository.AddRangeAsync([acquiredRelease], cancellationToken);
            await unitOfWork.CommitAsync(cancellationToken);

            if (alreadyStarted || await IsDownloading(release))
            {
                logger.LogDebug("Content {Title} - {Id} is already being downloaded, not starting new download",
                    release.ContentName.OrNonEmpty(series.Title), downloadId);
                return true;
            }

            var metadata = series.MetadataForDownloadRequest();
            metadata.SetKey(RequestConstants.AllowPartialChapterData, true);
            metadata.SetKey(RequestConstants.IsGroupedDownload, release.IsGroupedRelease);

            await downloadService.StartDownload(new DownloadRequestDto
            {
                Provider = release.Provider,
                Id = downloadId,
                BaseDir = series.BaseDir,
                TempTitle = release.ContentName,
                Metadata = metadata,
                DownloadUrl = release.DownloadUrl,
                StartImmediately = true,
                AcquiredReleaseId = acquiredRelease.Id,
                SourcePaths = files?.Select(f => f.SourcePath).ToList(),
                UpgradePaths = upgradePaths ?? [],
            });
            releaseMetrics.RecordDownload(release.Provider, ReleaseMetrics.DownloadStarted);

            return true;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error downloading content {Title} - {MonitoredSeriesId}", series.Title, series.Id);
            // Not in the history, so the next run tries again
            await unitOfWork.AcquiredReleaseRepository.Discard(acquiredRelease, CancellationToken.None);
            releaseMetrics.RecordDownload(release.Provider, ReleaseMetrics.DownloadFailed);

            connectionService.CommunicateException($"Error starting automatic download {series.Title} - {series.Id} - {series.Provider}", ex);

            return false;
        }
    }
}
