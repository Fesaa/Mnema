using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AutoMapper;
using AutoMapper.QueryableExtensions;
using Microsoft.EntityFrameworkCore;
using Mnema.API.Pages;
using Mnema.Models.DTOs.UI;
using Mnema.Models.Entities;

namespace Mnema.Database.Repositories;

public class PagesRepository(MnemaDataContext ctx, IMapper mapper) : AbstractEntityRepository<Page, PageDto>(ctx, mapper), IPagesRepository
{
    public Task<List<PageDto>> GetPageDtosForUser()
    {
        return Ctx.Pages
            .OrderBy(p => p.SortValue)
            .ProjectTo<PageDto>(Mapper.ConfigurationProvider)
            .ToListAsync();
    }

    public Task<List<Page>> GetPages()
    {
        return Ctx.Pages.ToListAsync();
    }

    public Task<Page?> GetPageById(Guid id)
    {
        return Ctx.Pages.FirstOrDefaultAsync(p => p.Id == id);
    }

    public async Task<int> GetHighestSort()
    {
        var result = await Ctx.Pages
            .Select(p => (int?)p.SortValue)
            .MaxAsync();

        return result ?? 0;
    }
}
