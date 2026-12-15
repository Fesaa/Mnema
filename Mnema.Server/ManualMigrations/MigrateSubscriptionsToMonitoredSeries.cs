// Legacy migration: reads obsolete members on purpose
#pragma warning disable CS0618
using System;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Mnema.Database;
using Mnema.Models.DTOs.Content;
using Mnema.Models.Entities.Content;

namespace Mnema.Server.ManualMigrations;

public class MigrateSubscriptionsToMonitoredSeries: ManualMigration
{
    protected override string MigrationName { get; } = nameof(MigrateSubscriptionsToMonitoredSeries);
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MnemaDataContext ctx, ILogger logger)
    {
        var subs = await ctx.Subscriptions.ToListAsync();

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

        await ctx.SaveChangesAsync();
    }
}
