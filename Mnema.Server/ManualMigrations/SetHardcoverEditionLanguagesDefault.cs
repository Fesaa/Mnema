using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Mnema.Database;
using Mnema.Metadata.Hardcover;
using Mnema.Models.Enums;

namespace Mnema.Server.ManualMigrations;

public class SetHardcoverEditionLanguagesDefault: ManualMigration {
    protected override string MigrationName => nameof(SetHardcoverEditionLanguagesDefault);
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MnemaDataContext ctx, ILogger logger)
    {
        var hardcoverSettings = await ctx.MetadataProviderSettings
            .Where(s => s.MetadataProvider == MetadataProvider.Hardcover)
            .FirstOrDefaultAsync();

        hardcoverSettings?.MetadataProviderSpecific.SetIfNotPresent(HardcoverMetadataConfiguration.EditionLanguages, ["English"]);

        await ctx.SaveChangesAsync();
    }
}
