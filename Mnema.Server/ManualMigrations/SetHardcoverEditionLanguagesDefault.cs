using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Mnema.API.Data;
using Mnema.Database;
using Mnema.Metadata.Hardcover;
using Mnema.Models.Enums;

namespace Mnema.Server.ManualMigrations;

[ManualMigration("2026-12-15T23:19:00", nameof(SetHardcoverEditionLanguagesDefault), MigrationStage.AfterSeed)]
public class SetHardcoverEditionLanguagesDefault(MnemaDataContext ctx): IManualMigration {
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var hardcoverSettings = await ctx.MetadataProviderSettings
            .Where(s => s.MetadataProvider == MetadataProvider.Hardcover)
            .FirstOrDefaultAsync(cancellationToken);

        hardcoverSettings?.MetadataProviderSpecific.SetIfNotPresent(HardcoverMetadataConfiguration.EditionLanguages, ["English"]);

        await ctx.SaveChangesAsync(cancellationToken);
    }
}
