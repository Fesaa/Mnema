using System;
using System.Threading;
using System.Threading.Tasks;
using Mnema.Common;
using Mnema.Models.DTOs.UI;

namespace Mnema.API.Pages;

public interface IPagesService
{
    Task UpdatePage(PageDto dto);
    Task SetPageDefaults(Guid pageId, MetadataBag defaults, CancellationToken cancellationToken);
    Task OrderPages(Guid[] ids);
}
