using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Mnema.Common;
using Mnema.Models.DTOs.Content;
using Mnema.Models.Enums;

namespace Mnema.API.Search;

public interface ISearchService
{
    Task<PagedList<SearchResult>> Search(SearchRequest searchRequest, PaginationParams paginationParams,
        CancellationToken cancellationToken);

    Task<List<FeedRelease>> SearchReleases(List<Provider> providers, CancellationToken cancellationToken);

    Task<ReleasePage> SearchReleasePageForSeries(MonitoredSeriesSlimDto series, int page, MetadataBag? metadata = null, Action<string, float>? onTitle = null, CancellationToken cancellationToken = default);

    Task<List<FeedRelease>> SearchReleasesForSeries(MonitoredSeriesSlimDto series, MetadataBag? metadata = null, Action<string, float>? onTitle = null, CancellationToken cancellationToken = default);
}
