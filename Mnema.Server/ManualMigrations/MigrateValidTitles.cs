// Legacy migration: reads obsolete members on purpose
#pragma warning disable CS0618
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Mnema.API.Data;
using Mnema.Database;
using Mnema.Database.Extensions;
using Mnema.Models.Entities.Content;

namespace Mnema.Server.ManualMigrations;

[ManualMigration("2026-09-18T20:26:00", nameof(MigrateValidTitles), MigrationStage.AfterSeed)]
public class MigrateValidTitles(MnemaDataContext ctx): IManualMigration
{
    private const int BatchSize = 100;

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        await foreach (var monitoredSeries in ctx.MonitoredSeries.BatchAsync(BatchSize, cancellationToken))
        {
            foreach (var series in monitoredSeries)
            {
                series.SearchTitles =
                [
                    .. series.ValidTitles.Select(t => new SearchTitle
                    {
                        Title = t,
                    })
                ];
            }

            await ctx.SaveChangesAsync(cancellationToken);
            ctx.ChangeTracker.Clear();
        }
    }
}
