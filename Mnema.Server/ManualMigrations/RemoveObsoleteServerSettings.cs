using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Mnema.API.Data;
using Mnema.Database;

namespace Mnema.Server.ManualMigrations;

[ManualMigration("2026-11-07T02:09:00", nameof(RemoveObsoleteServerSettings), MigrationStage.AfterSeed)]
public class RemoveObsoleteServerSettings(MnemaDataContext ctx): IManualMigration
{
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        await ctx.ServerSettings
            .Where(s => s.Key == "metadataProviderSettings"
                        || s.Key == "maxConcurrentTorrents"
                        || s.Key == "subscriptionRefreshHour")
            .ExecuteDeleteAsync(cancellationToken);
    }
}
