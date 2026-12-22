using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Hangfire;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Mnema.API.Activities;
using Mnema.API.Connections;
using Mnema.API.Data;
using Mnema.API.Monitoring;
using Mnema.API.Scheduling;
using Mnema.Common.Extensions;
using Mnema.Models.Enums;

namespace Mnema.Services.Scheduled;

internal class MonitoredSeriesMetadataScheduler(
    ILogger<MonitoredSeriesMetadataScheduler> logger,
    IServiceScopeFactory scopeFactory,
    IRecurringJobManagerV2 recurringJobManager,
    IActivityService activityService
): IScheduled
{
    private const string JobId = "monitored-series.metadata";
    private const string CronJob = "0 1 * * *";
    private const int FetchDelay = 100;
    private static readonly RecurringJobOptions RecurringJobOptions = new()
    {
        TimeZone = TimeZoneInfo.Local
    };

    public Task EnsureScheduledAsync(CancellationToken cancellationToken)
    {
        logger.LogDebug("Registering Monitored Series metadata refresher @ {CronJob}", CronJob);

        recurringJobManager.AddOrUpdate<MonitoredSeriesMetadataScheduler>(JobId,
            s => s.ReloadMetadataAsync(CancellationToken.None),
            CronJob, RecurringJobOptions);

        return Task.CompletedTask;
    }

    public async Task ReloadMetadataAsync(CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var connectionService = scope.ServiceProvider.GetRequiredService<IConnectionService>();

        var series = await unitOfWork.MonitoredSeriesRepository.GetSeriesEligibleForRefresh(ct);

        if (series.Count == 0)
            return;

        var providerSettings = await unitOfWork.ProviderSettingsRepository.GetAllSettings(ct);
        var enabledProviders = providerSettings.Where(ps => ps.IsEnabled).Select(ps => ps.Provider).ToHashSet();

        logger.LogDebug("{Amount} series eligible for refresh", series.Count);

        var sw = Stopwatch.StartNew();
        var failures = 0;
        var processed = 0;

        await using var activity = activityService.Start(ActivityCategory.Metadata, "Refreshing series metadata");

        foreach (var mSeries in series)
        {
            activity.Update($"{processed + 1} of {series.Count}: {mSeries.Title}", stageProgress: (float)processed / series.Count);
            processed++;

            if (!enabledProviders.Contains(mSeries.Provider))
            {
                logger.LogDebug("Skipping refresh for {Title} - {Provider} as provider is disabled", mSeries.Title, mSeries.Provider);
                continue;
            }

            logger.LogDebug("Refreshing metadata for {Title} - {Provider}", mSeries.Title, mSeries.Provider);

            try
            {
                using var seriesScope = scopeFactory.CreateScope();
                var monitoredSeriesService = seriesScope.ServiceProvider.GetRequiredService<IMonitoredSeriesService>();

                await monitoredSeriesService.RefreshMetadata(mSeries.Id, ct);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Failed to refresh metadata for {Title} - {Provider}", mSeries.Title, mSeries.Provider);
                failures++;

                connectionService.CommunicateException($"Failed to refresh metadata for {mSeries.Title} - {mSeries.Provider}", ex);
            }

            await Task.Delay(TimeSpan.FromMilliseconds(FetchDelay), ct);
        }

        logger.LogInformation("Refreshed metadata for {Amount} series in {Elapsed}",
            series.Count, TimeSpan.FromMilliseconds(sw.Elapsed.TotalMilliseconds - FetchDelay * series.Count).ToReadableString());

        if (failures > 0)
            logger.LogWarning("Failed to refresh metadata for {Amount} series", failures);

        if (failures == series.Count)
        {
            activity.Failed($"All {failures} series failed to refresh");
        }
        else
        {
            activity.Success(failures > 0
                ? $"{series.Count} series checked, {failures} failed"
                : $"{series.Count} series checked");
        }
    }
}
