using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Mnema.API.Data;
using Mnema.Database;
using Mnema.Models.Entities.Content;
using Mnema.Models.Enums;

namespace Mnema.Server.ManualMigrations;

[ManualMigration("2026-12-26T14:28:00", nameof(MigrateMadokamiToProviderSettings), MigrationStage.AfterSeed)]
public class MigrateMadokamiToProviderSettings(MnemaDataContext ctx): IManualMigration
{
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        #pragma warning disable CS0618
        var integration = await ctx.Integrations
            .Where(i => i.Type == IntegrationType.Madokami)
            .FirstOrDefaultAsync(cancellationToken);
        #pragma warning restore CS0618
        if (integration is null) return;

        var providerSettings = await ctx.ProviderSettings
            .Where(s => s.Provider == Provider.MadoKami)
            .SingleAsync(cancellationToken);

        foreach (var keyValuePair in integration.Metadata)
        {
            providerSettings.Settings[keyValuePair.Key] = keyValuePair.Value;
        }

        ctx.ProviderSettings.Update(providerSettings);
        await ctx.SaveChangesAsync(cancellationToken);
    }
}
