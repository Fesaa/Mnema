using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Mnema.API.Content.Downloads;
using Mnema.API.Data;
using Mnema.Common.Extensions;
using Mnema.Models.DTOs.Content;
using Mnema.Models.Entities;
using Mnema.Models.Entities.Content;
using Mnema.Models.Enums;

namespace Mnema.Services;

internal class DownloadService(ILogger<DownloadService> logger, IServiceScopeFactory scopeFactory, IUnitOfWork unitOfWork) : IDownloadService
{
    public async Task StartDownload(DownloadRequestDto request)
    {
        using var scope = scopeFactory.CreateScope();
        var contentManager = scope.ServiceProvider.GetRequiredKeyedService<IContentManager>(request.Provider);

        var providerSettings = await unitOfWork.ProviderSettingsRepository.GetSettingsForProvider(request.Provider, CancellationToken.None);
        if (providerSettings.Settings.GetKey(ProviderSettings.BlockAutomaticDownloads) && request.StartImmediately)
        {
            logger.LogTrace("Automatic downloads are blocked for {Provider}, setting StartImmediately to false", request.Provider.ToString());
            request.StartImmediately = false;
        }

        // The watcher adds its own releases
        if (request.AcquiredReleaseId != null)
        {
            await contentManager.Download(request);
            return;
        }

        // Picked by hand, so the profile doesn't matter
        request.ReplaceExisting = request.GetKey(RequestConstants.MonitoredSeriesId) != null;

        var releaseUnitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var release = await AddManualRelease(releaseUnitOfWork, request);

        try
        {
            await contentManager.Download(request);
        }
        catch when (release != null)
        {
            // Never started, I.e. it's already being downloaded
            await releaseUnitOfWork.AcquiredReleaseRepository.Discard(release);
            throw;
        }
    }

    private async Task<AcquiredRelease?> AddManualRelease(IUnitOfWork releaseUnitOfWork, DownloadRequestDto request)
    {
        var release = new AcquiredRelease
        {
            MonitoredSeriesId = request.GetKey(RequestConstants.MonitoredSeriesId),
            Provider = request.Provider,
            ReleaseId = request.Id,
            ExternalId = request.Id,
            Title = request.ReleaseName.OrNonEmpty(request.TempTitle, request.Id),
            DownloadUrl = request.DownloadUrl,
            Origin = AcquisitionOrigin.Manual,
            State = AcquisitionState.Pending,
        };

        try
        {
            await releaseUnitOfWork.AcquiredReleaseRepository.AddRangeAsync([release]);
            await releaseUnitOfWork.CommitAsync();

            request.AcquiredReleaseId = release.Id;
            return release;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to add {Title} to the history, downloading without it", release.Title);
            return null;
        }
    }

    public Task CancelDownload(StopRequestDto request)
    {
        using var scope = scopeFactory.CreateScope();
        var contentManager = scope.ServiceProvider.GetRequiredKeyedService<IContentManager>(request.Provider);

        return contentManager.StopDownload(request);
    }

    public async Task<IList<DownloadInfo>> GetCurrentContent()
    {
        var downloads = new List<DownloadInfo>();

        using var scope = scopeFactory.CreateScope();
        foreach (var provider in Enum.GetValues<Provider>())
        {
            var contentManager = scope.ServiceProvider.GetKeyedService<IContentManager>(provider);
            if (contentManager == null)
            {
                logger.LogWarning("{Provider} has had no content manager registered, skipping", provider.ToString());
                continue;
            }

            try
            {
                var content = await contentManager.GetAllContent(provider);

                downloads.AddRange(content.Select(c => c.DownloadInfo));
            }
            catch (Exception e)
            {
                logger.LogWarning(e, "Failed to include content from {Provider}", provider.ToString());
            }
        }

        return downloads;
    }

    public Task<bool> HasContent(Provider provider, string id)
    {
        using var scope = scopeFactory.CreateScope();
        var contentManager = scope.ServiceProvider.GetRequiredKeyedService<IContentManager>(provider);

        return contentManager.HasContent(provider, id);
    }
}
