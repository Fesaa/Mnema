using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Mnema.Common;
using Mnema.Database;
using Mnema.Integrations.Kavita;
using Mnema.Models.Entities;
using Mnema.Models.Entities.Content;

namespace Mnema.Server.ManualMigrations;

/// <summary>
/// Path mappings used to be configured on the Kavita connection, now they are part of the Kavita integration
/// as they are also used when importing
/// </summary>
public class MigrateKavitaPathMappings: ManualMigration
{
    // Mnema (Src) to Kavita (Dest), as configured on the connection
    private sealed record OldBaseDirMapping
    {
        public string Src { get; init; } = string.Empty;
        public string Dest { get; init; } = string.Empty;
    }

    private static readonly IMetadataKey<List<OldBaseDirMapping>> OldBaseDirMappings = MetadataKeys.JsonArray<OldBaseDirMapping>("basedir-mappings");

    protected override string MigrationName => nameof(MigrateKavitaPathMappings);

    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MnemaDataContext ctx, ILogger logger)
    {
        var connections = await ctx.Connections
            .Where(c => c.Type == ConnectionType.Kavita)
            .ToListAsync();

        var withMappings = connections
            .Where(c => c.Metadata.HasKey(OldBaseDirMappings))
            .ToList();
        if (withMappings.Count == 0) return;

        var integration = await ctx.Integrations.FirstOrDefaultAsync(i => i.Type == IntegrationType.Kavita);
        if (integration == null)
        {
            // Nothing to move them to, keep them rather than losing them
            logger.LogWarning("Found path mappings on a Kavita connection, but Kavita is not configured as an integration. Not migrating them");
            return;
        }

        var mappings = integration.Metadata.GetKey(KavitaConfigurationProvider.PathMappings);

        foreach (var connection in withMappings)
        {
            foreach (var old in connection.Metadata.GetKey(OldBaseDirMappings))
            {
                if (string.IsNullOrWhiteSpace(old.Src) || string.IsNullOrWhiteSpace(old.Dest)) continue;

                var mapping = new KavitaPathMapping { Kavita = old.Dest, Mnema = old.Src };
                if (!mappings.Contains(mapping)) mappings.Add(mapping);
            }

            connection.Metadata.Remove(OldBaseDirMappings.Key);
        }

        integration.Metadata.SetKey(KavitaConfigurationProvider.PathMappings, mappings);

        await ctx.SaveChangesAsync();
    }
}
