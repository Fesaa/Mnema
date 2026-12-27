using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Mnema.API.Data;
using Mnema.Database;

namespace Mnema.Server.ManualMigrations;

[ManualMigration("2026-12-27T16:15:00", nameof(EnsureColumnsAreEncrypted), MigrationStage.AfterDatabaseMigration)]
public class EnsureColumnsAreEncrypted(MnemaDataContext ctx): IManualMigration
{
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        foreach (var e in await ctx.Integrations.ToListAsync(cancellationToken))
        {
            ctx.Entry(e).Property(x => x.Metadata).IsModified = true;
        }

        foreach (var e in await ctx.ProviderSettings.ToListAsync(cancellationToken))
        {
            ctx.Entry(e).Property(x => x.Settings).IsModified = true;
        }

        foreach (var e in await ctx.Connections.ToListAsync(cancellationToken))
        {
            ctx.Entry(e).Property(x => x.Metadata).IsModified = true;
        }

        foreach (var e in await ctx.AuthKeys.ToListAsync(cancellationToken))
        {
            ctx.Entry(e).Property(x => x.Key).IsModified = true;
        }

        await ctx.SaveChangesAsync(cancellationToken);
    }
}
