using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Mnema.Common;
using Mnema.Common.Exceptions;
using Mnema.Models.DTOs.UI;
using Mnema.Models.Enums;

namespace Mnema.API.Pages;

public interface IPagesService
{
    Task UpdatePage(PageDto dto);
    Task SetPageDefaults(Guid pageId, MetadataBag defaults, CancellationToken cancellationToken);
    Task OrderPages(Guid[] ids);
    /// <summary>
    /// The metadata fields of the provider, and those linking the download to external metadata
    /// </summary>
    /// <exception cref="NotFoundException">The provider has no repository</exception>
    Task<List<FormFieldDefinition>> GetDownloadMetadata(Provider provider, CancellationToken cancellationToken);
}
