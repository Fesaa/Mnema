using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Mnema.API.Data;
using Mnema.API.Metadata;
using Mnema.API.Monitoring;
using Mnema.Database;
using Mnema.Models.Publication;

namespace Mnema.Server.ManualMigrations;

[ManualMigration("2026-04-10T21:48:00", nameof(PinMonitoredSeriesTitles), MigrationStage.AfterDatabaseMigration)]
public class PinMonitoredSeriesTitles(MnemaDataContext ctx, IMetadataResolver metadataResolver, ILogger<PinMonitoredSeriesTitles> logger): IManualMigration
{
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var preferences = await ctx.Preferences.FirstOrDefaultAsync(cancellationToken);
        if (preferences is not { PinSubscriptionTitles: true }) return;

        var monitoredSeries = await ctx.MonitoredSeries.ToListAsync(cancellationToken);
        foreach (var series in monitoredSeries
                     .Where(m => string.IsNullOrEmpty(m.TitleOverride)))
        {
            var metadata = series.MetadataForDownloadRequest();

            Series? resolvedSeries;
            try
            {
                resolvedSeries = await metadataResolver.ResolveSeriesAsync(series.Provider, metadata);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Failed to resolve series for {Title}, cannot set title override", series.Title);
                await Task.Delay(250, cancellationToken);
                continue;
            }

            if (resolvedSeries == null || string.IsNullOrEmpty(resolvedSeries.Title))
            {
                logger.LogWarning("Skipping title pin for series {Title} because it could not be resolved", series.Title);
                continue;
            }

            logger.LogDebug("Setting title override for {Title} to {ResolvedTitle}", series.Title, resolvedSeries.Title);
            series.TitleOverride = resolvedSeries.Title;

            await Task.Delay(250, cancellationToken);
        }

        await ctx.SaveChangesAsync(cancellationToken);
    }
}
