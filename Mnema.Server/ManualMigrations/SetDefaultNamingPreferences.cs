using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Mnema.API.Content.Parsing;
using Mnema.API.Data;
using Mnema.Database;

namespace Mnema.Server.ManualMigrations;

[ManualMigration("2026-08-03T18:24:00", nameof(SetDefaultNamingPreferences), MigrationStage.AfterSeed)]
public class SetDefaultNamingPreferences(MnemaDataContext ctx): IManualMigration
{
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var pref = await ctx.Preferences.SingleAsync(cancellationToken);

        if (string.IsNullOrEmpty(pref.ChapterFileFormat))
            pref.ChapterFileFormat = INamingService.DefaultChapterFormat;
        if (string.IsNullOrEmpty(pref.OneShotFileFormat))
            pref.OneShotFileFormat = INamingService.DefaultOneShotFormat;
        if (string.IsNullOrEmpty(pref.BookFileFormat))
            pref.BookFileFormat = INamingService.DefaultBookFormat;

        await ctx.SaveChangesAsync(cancellationToken);
    }
}
