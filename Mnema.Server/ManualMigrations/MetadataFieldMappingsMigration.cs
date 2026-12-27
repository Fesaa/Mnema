// Legacy migration: reads obsolete members on purpose
#pragma warning disable CS0618
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Mnema.API.Data;
using Mnema.Database;
using Mnema.Models.DTOs;
using Mnema.Models.Enums;

namespace Mnema.Server.ManualMigrations;

[ManualMigration("2026-08-02T16:47:00", nameof(MetadataFieldMappingsMigration), MigrationStage.AfterSeed)]
public class MetadataFieldMappingsMigration(MnemaDataContext ctx): IManualMigration
{
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var preferences = await ctx.Preferences.SingleAsync(cancellationToken);

        preferences.MetadataFieldMappings = preferences.TagMappings
            .SelectMany(tm => new List<MetadataFieldMappingDto>()
            {
                new()
                {
                    SourceType = MetadataFieldType.Genre,
                    DestinationType = MetadataFieldType.Genre,
                    SourceValue = tm.OriginTag,
                    DestinationValue = tm.DestinationTag,
                    ExcludeFromSource = true,
                },
                new()
                {
                    SourceType = MetadataFieldType.Tag,
                    DestinationType = MetadataFieldType.Tag,
                    SourceValue = tm.OriginTag,
                    DestinationValue = tm.DestinationTag,
                    ExcludeFromSource = true,
                }
            })
            .Concat(preferences.ConvertToGenreList.Select(g => new MetadataFieldMappingDto
            {
                SourceType = MetadataFieldType.Tag,
                DestinationType = MetadataFieldType.Genre,
                SourceValue = g,
                DestinationValue = g,
                ExcludeFromSource = true
            }))
            .ToList();


        await ctx.SaveChangesAsync(cancellationToken);
    }
}
