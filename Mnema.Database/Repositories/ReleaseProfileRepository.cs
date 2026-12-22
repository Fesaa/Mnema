using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AutoMapper;
using Microsoft.EntityFrameworkCore;
using Mnema.API.Content.Releases;
using Mnema.Models.DTOs.Content;
using Mnema.Models.Entities.Content;

namespace Mnema.Database.Repositories;

public class ReleaseProfileRepository(MnemaDataContext ctx, IMapper mapper)
    : AbstractEntityRepository<ReleaseProfile, ReleaseProfileDto>(ctx, mapper), IReleaseProfileRepository
{
    public async Task<ReleaseProfile?> GetForSeries(Guid? monitoredSeriesId, CancellationToken cancellationToken = default)
    {
        var profiles = await DbSet
            .AsNoTracking()
            .Where(p => p.IsDefault || Ctx.MonitoredSeries.Any(s => s.Id == monitoredSeriesId && s.ReleaseProfileId == p.Id))
            .Select(p => new { Profile = p, IsOwn = Ctx.MonitoredSeries.Any(s => s.Id == monitoredSeriesId && s.ReleaseProfileId == p.Id) })
            .ToListAsync(cancellationToken);

        return profiles.OrderByDescending(p => p.IsOwn).FirstOrDefault()?.Profile;
    }

    public async Task ClearDefault(Guid exceptId, CancellationToken cancellationToken = default)
    {
        foreach (var profile in await DbSet.Where(p => p.IsDefault && p.Id != exceptId).ToListAsync(cancellationToken))
        {
            profile.IsDefault = false;
        }
    }
}
