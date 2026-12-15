using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Mnema.Database;

namespace Mnema.Server.ManualMigrations;

public class MigrateImportScansRole : ManualMigration
{
    private const string OldRole = "ImportScans";
    private const string NewRole = "ImportRuns";

    protected override string MigrationName => nameof(MigrateImportScansRole);

    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MnemaDataContext ctx, ILogger logger)
    {
        var keys = (await ctx.AuthKeys.ToListAsync()).Where(k => k.Roles.Contains(OldRole)).ToList();

        foreach (var key in keys)
        {
            key.Roles = key.Roles
                .Select(r => r == OldRole ? NewRole : r)
                .Distinct()
                .ToList();
        }

        await ctx.SaveChangesAsync();
    }
}
