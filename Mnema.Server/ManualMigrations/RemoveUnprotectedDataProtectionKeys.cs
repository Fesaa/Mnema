using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Mnema.API.Data;
using Mnema.Database;

namespace Mnema.Server.ManualMigrations;

[ManualMigration("2026-12-27T13:00:00", nameof(RemoveUnprotectedDataProtectionKeys), MigrationStage.BeforeDatabaseMigration)]
public class RemoveUnprotectedDataProtectionKeys(MnemaDataContext ctx) : IManualMigration
{
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        if (!await ctx.TableExists(nameof(MnemaDataContext.DataProtectionKeys), cancellationToken))
        {
            return;
        }

        await ctx.Database.ExecuteSqlRawAsync(
            """DELETE FROM "DataProtectionKeys" WHERE "Xml" NOT LIKE '%encryptedSecret%'""",
            cancellationToken);
    }
}
