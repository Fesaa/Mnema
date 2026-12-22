#pragma warning disable CS0618
using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Mnema.Common.Extensions;
using Mnema.Database;
using Mnema.Models.Entities.Content;

namespace Mnema.Server.ManualMigrations;

public class MigrateContentReleasesToAcquiredReleases: ManualMigration
{
    // Drop old releases
    private static readonly TimeSpan KeepFor = TimeSpan.FromDays(7);

    protected override string MigrationName => nameof(MigrateContentReleasesToAcquiredReleases);

    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MnemaDataContext ctx, ILogger logger)
    {
        var since = DateTime.UtcNow - KeepFor;

        var releases = await ctx.ContentReleases
            .AsNoTracking()
            .Where(r => r.Type == ReleaseType.Processed && r.CreatedUtc >= since)
            .ToListAsync();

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

        await ctx.SaveChangesAsync();
    }
}
