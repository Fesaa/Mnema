// Legacy migration: reads obsolete members on purpose
#pragma warning disable CS0618
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Mnema.API.Data;
using Mnema.Database;
using Mnema.Models.DTOs.Content;
using Mnema.Models.Entities.Content;

namespace Mnema.Server.ManualMigrations;

[ManualMigration("2026-01-20T20:19:00", nameof(MigrateSubscriptionsToMonitoredSeries), MigrationStage.AfterDatabaseMigration)]
public class MigrateSubscriptionsToMonitoredSeries(MnemaDataContext ctx): IManualMigration
{
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var subs = await ctx.Subscriptions.ToListAsync(cancellationToken);

        foreach (var subscription in subs)
        {
            ctx.MonitoredSeries.Add(new MonitoredSeries
            {
                Title = subscription.Title,
                BaseDir = subscription.BaseDir,
                Metadata = subscription.Metadata,
                ExternalId = subscription.ContentId,
                Provider = subscription.Provider,
                TitleOverride = subscription.Metadata.GetKey(RequestConstants.TitleOverride) ?? string.Empty,
                ContentFormat = subscription.Metadata.GetKey(RequestConstants.ContentFormatKey),
                Format = subscription.Metadata.GetKey(RequestConstants.FormatKey),
                Chapters = [],
                CoverUrl = string.Empty,
                HardcoverId = string.Empty,
                MangaBakaId = string.Empty,
                RefUrl = string.Empty,
                Summary = string.Empty,
                ValidTitles = []
            });
        }

        await ctx.SaveChangesAsync(cancellationToken);
    }
}
