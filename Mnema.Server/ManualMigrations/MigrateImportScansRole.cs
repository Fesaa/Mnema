using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Mnema.API.Data;
using Mnema.Database;

namespace Mnema.Server.ManualMigrations;

[ManualMigration("2026-12-13T15:31:00", nameof(MigrateImportScansRole), MigrationStage.AfterSeed)]
public class MigrateImportScansRole(MnemaDataContext ctx): IManualMigration
{
    private const string OldRole = "ImportScans";
    private const string NewRole = "ImportRuns";

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var keys = (await ctx.AuthKeys.ToListAsync(cancellationToken)).Where(k => k.Roles.Contains(OldRole)).ToList();

        foreach (var key in keys)
        {
            key.Roles = key.Roles
                .Select(r => r == OldRole ? NewRole : r)
                .Distinct()
                .ToList();
        }

        await ctx.SaveChangesAsync(cancellationToken);
    }
}
