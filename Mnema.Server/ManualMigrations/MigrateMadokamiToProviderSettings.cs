using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Mnema.Database;
using Mnema.Models.Entities.Content;
using Mnema.Models.Enums;

namespace Mnema.Server.ManualMigrations;

public class MigrateMadokamiToProviderSettings: ManualMigration
{
    protected override string MigrationName => nameof(MigrateMadokamiToProviderSettings);
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MnemaDataContext ctx, ILogger logger)
    {
        #pragma warning disable CS0618
        var integration = await ctx.Integrations
            .Where(i => i.Type == IntegrationType.Madokami)
            .FirstOrDefaultAsync();
        #pragma warning restore CS0618
        if (integration is null) return;

        var providerSettings = await ctx.ProviderSettings
            .Where(s => s.Provider == Provider.MadoKami)
            .SingleAsync();

        foreach (var keyValuePair in integration.Metadata)
        {
            providerSettings.Settings[keyValuePair.Key] = keyValuePair.Value;
        }

        ctx.ProviderSettings.Update(providerSettings);
        await ctx.SaveChangesAsync();
    }
}
