using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Mnema.API.Content.Providers;
using Mnema.Common;
using Mnema.Models.DTOs.Content;
using Mnema.Models.DTOs.UI;
using Mnema.Models.Entities.Content;
using Mnema.Models.Publication;

namespace Mnema.Providers;

public class NoOpRepository: IRepository
{
    public Task<PagedList<SearchResult>> Search(SearchRequest request, PaginationParams pagination, CancellationToken cancellationToken)
    {
        return Task.FromResult(PagedList<SearchResult>.Empty());
    }

    public Task<IList<ContentRelease>> GetRecentlyUpdated(CancellationToken cancellationToken)
    {
        return Task.FromResult<IList<ContentRelease>>(new List<ContentRelease>());
    }

    public Task<List<FormFieldDefinition>> DownloadMetadata(CancellationToken cancellationToken)
    {
        return Task.FromResult<List<FormFieldDefinition>>([]);
    }

    public Task<List<FormFieldDefinition>> Modifiers(CancellationToken cancellationToken)
    {
        return Task.FromResult<List<FormFieldDefinition>>([]);
    }

    public Task<Series> SeriesInfo(DownloadRequestDto request, CancellationToken cancellationToken)
    {
        return Task.FromResult(new Series
        {
            Id = string.Empty,
            Title = string.Empty,
            Summary = string.Empty,
            Status = PublicationStatus.Ongoing,
            Tags = [],
            People = [],
            Links = [],
            Chapters = []
        });
    }

    public Task<IList<DownloadUrl>> ChapterUrls(MetadataBag metadata, Chapter chapter,
        CancellationToken cancellationToken)
    {
        return Task.FromResult<IList<DownloadUrl>>(new List<DownloadUrl>());
    }
}
