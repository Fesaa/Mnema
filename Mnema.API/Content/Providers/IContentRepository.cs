using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Mnema.Common;
using Mnema.Common.Exceptions;
using Mnema.Models.DTOs.Content;
using Mnema.Models.DTOs.UI;
using Mnema.Models.Entities.Content;

namespace Mnema.API.Content.Providers;

public interface IContentRepository
{
    /// <summary>
    ///     Search for possible content to download given a request
    /// </summary>
    /// <param name="request"></param>
    /// <param name="pagination"></param>
    /// <param name="cancellationToken"></param>
    /// <returns></returns>
    /// <exception cref="Mnema.Common.Exceptions.MnemaException">If something outside our control fails</exception>
    Task<PagedList<SearchResult>> Search(SearchRequest request, PaginationParams pagination,
        CancellationToken cancellationToken);

    /// <summary>
    ///     Retrieve all recently updated series
    /// </summary>
    /// <param name="cancellationToken"></param>
    /// <returns></returns>
    Task<IList<FeedRelease>> GetRecentlyUpdated(CancellationToken cancellationToken);

    Task<ReleasePage> SearchReleases(string title, int page, CancellationToken cancellationToken)
        => throw new BadRequestException("This provider cannot be searched for releases");

    /// <summary>
    ///     Get <see cref="DownloadMetadata" /> for the provider
    /// </summary>
    /// <param name="cancellationToken"></param>
    /// <returns></returns>
    Task<List<FormFieldDefinition>> DownloadMetadata(CancellationToken cancellationToken);

    /// <summary>
    ///     Get all <see cref="FormFieldDefinition" />s avaible for search for the provider
    /// </summary>
    /// <param name="cancellationToken"></param>
    /// <returns></returns>
    Task<List<FormFieldDefinition>> Modifiers(CancellationToken cancellationToken);
}
