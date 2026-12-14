using System;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Mnema.Common;
using Mnema.Database;
using Mnema.Integrations.Kavita;
using Mnema.Models.Entities;
using Mnema.Models.Entities.Content;

namespace Mnema.Server.ManualMigrations;

public class ManualMigrateKavitaIntegration: ManualMigration
{
    // Old Connection keys
    private static readonly IMetadataKey<string> ApiKey = MetadataKeys.String("api-key");
    private static readonly IMetadataKey<string> UrlKey = MetadataKeys.String("url");

    protected override string MigrationName => nameof(ManualMigrateKavitaIntegration);
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MnemaDataContext ctx, ILogger logger)
    {
        var kavita = await ctx.Connections.FirstOrDefaultAsync(c => c.Type == ConnectionType.Kavita);
        if (kavita is null) return;

        var kavitaIntegration = new Integration
        {
            Name = nameof(IntegrationType.Kavita),
            Type = IntegrationType.Kavita,
            IsFailed = false,
            FailedAt = null,
            Metadata = new MetadataBag()
        };

        var apiKey = kavita.Metadata.GetKey(ApiKey);
        if (!string.IsNullOrEmpty(apiKey))
        {
            kavitaIntegration.Metadata.SetKey(KavitaConfigurationProvider.ApiKey, apiKey);
        }

        var urlKey = kavita.Metadata.GetKey(UrlKey);
        if (!string.IsNullOrEmpty(urlKey))
        {
            kavitaIntegration.Metadata.SetKey(KavitaConfigurationProvider.UrlKey, urlKey);
        }

        ctx.Integrations.Add(kavitaIntegration);

        await ctx.SaveChangesAsync();
    }
}
