using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using AutoMapper;
using Microsoft.EntityFrameworkCore;
using Mnema.API.Settings;
using Mnema.Common;
using Mnema.Database.Extensions;
using Mnema.Models.Entities;
using Mnema.Models.Enums;

namespace Mnema.Database.Repositories;

public class ProviderSettingsRepository(MnemaDataContext ctx, IMapper mapper): IProviderSettingsRepository
{
    private static readonly List<Provider> ConfigurableProviders = Enum.GetValues<Provider>()
        .Where(p => p != Provider.GenericFile)
        .Where(p => typeof(Provider).GetField(p.ToString())?.GetCustomAttribute<ObsoleteAttribute>() == null)
        .ToList();

    public Task<ProviderSettings> GetSettingsForProvider(Provider provider, CancellationToken ct)
    {
        return ctx.ProviderSettings
            .Where(ps => ps.Provider == provider)
            .SingleAsync(ct);
    }

    public Task<List<ProviderSettings>> GetAllSettings(CancellationToken ct)
    {
        return ctx.ProviderSettings.ToListAsync(ct);
    }

    public Task<PagedList<ProviderSettings>> GetSettingsPaged(PaginationParams paginationParams, CancellationToken ct)
    {
        return ctx.ProviderSettings
            .AsNoTracking()
            .Where(ps => ConfigurableProviders.Contains(ps.Provider))
            .OrderBy(ps => ps.Provider)
            .AsPagedList(paginationParams, ct);
    }

    public void Update(ProviderSettings settings)
    {
        ctx.ProviderSettings.Update(settings).State = EntityState.Modified;
    }

    public void Add(ProviderSettings settings)
    {
        ctx.ProviderSettings.Add(settings).State = EntityState.Added ;
    }

    public void Remove(ProviderSettings settings)
    {
        ctx.ProviderSettings.Remove(settings).State = EntityState.Deleted;
    }
}
