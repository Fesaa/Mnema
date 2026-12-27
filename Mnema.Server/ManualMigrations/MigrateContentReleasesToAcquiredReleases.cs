#pragma warning disable CS0618
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Mnema.API.Data;
using Mnema.Common.Extensions;
using Mnema.Database;
using Mnema.Models.Entities.Content;

namespace Mnema.Server.ManualMigrations;

[ManualMigration("2026-12-22T23:57:00", nameof(MigrateContentReleasesToAcquiredReleases), MigrationStage.AfterSeed)]
public class MigrateContentReleasesToAcquiredReleases(MnemaDataContext ctx): IManualMigration
{
    // Drop old releases
    private static readonly TimeSpan KeepFor = TimeSpan.FromDays(7);

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var since = DateTime.UtcNow - KeepFor;

        var releases = await ctx.ContentReleases
            .AsNoTracking()
            .Where(r => r.Type == ReleaseType.Processed && r.CreatedUtc >= since)
            .ToListAsync(cancellationToken);

        ctx.AcquiredReleases.AddRange(releases.Select(r => new AcquiredRelease
        {
            Provider = r.Provider,
            ReleaseId = r.ReleaseId,
            ExternalId = r.ContentId.OrNonEmpty(r.ReleaseId),
            Title = r.ReleaseName.OrNonEmpty(r.ContentName),
            DownloadUrl = r.DownloadUrl,
            ReleaseDate = r.ReleaseDate,
            Origin = AcquisitionOrigin.Feed,
            State = AcquisitionState.Imported,
            CreatedUtc = r.CreatedUtc,
        }));

        await ctx.SaveChangesAsync(cancellationToken);
    }
}
