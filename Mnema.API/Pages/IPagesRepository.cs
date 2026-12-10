using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Mnema.API.Data;
using Mnema.Models.DTOs.UI;
using Mnema.Models.Entities;

namespace Mnema.API.Pages;

public interface IPagesRepository: IEntityRepository<Page, PageDto>
{
    Task<List<PageDto>> GetPageDtosForUser();
    Task<List<Page>> GetPages();
    Task<Page?> GetPageById(Guid id);
    Task<int> GetHighestSort();

    Task DeletePage(Guid id);

    void Add(Page page);
    void Update(Page page);
}
