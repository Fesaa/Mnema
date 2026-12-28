using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Mnema.API.Data;
using Mnema.Common;
using Mnema.Database;
using Mnema.Models.Entities;
using Mnema.Models.Enums;

namespace Mnema.Server.ManualMigrations;

[ManualMigration("2026-08-07T00:52:00", nameof(MigrateLinkPreferences), MigrationStage.AfterSeed)]
public class MigrateLinkPreferences(MnemaDataContext ctx, ILogger<MigrateLinkPreferences> logger): IManualMigration
{
    internal static readonly IMetadataKey<List<LinkFilter>> LinkFilters = MetadataKeys.JsonArray<LinkFilter>(nameof(LinkFilters));

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var mangaBakaPreferences = await ctx.MetadataProviderSettings
            .Where(s => s.MetadataProvider == MetadataProvider.Mangabaka).SingleAsync(cancellationToken);
        var preferences = await ctx.Preferences.SingleAsync(cancellationToken);

        var links = mangaBakaPreferences.GetKey(LinkFilters);
        if (links.Count == 0) return;

        preferences.LinkFilters = links;
        mangaBakaPreferences.MetadataProviderSpecific.Remove(LinkFilters.Key);
        ctx.MetadataProviderSettings.Update(mangaBakaPreferences);

        await ctx.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Migrated {Count} link filters to global preferences", links.Count);
    }
}
