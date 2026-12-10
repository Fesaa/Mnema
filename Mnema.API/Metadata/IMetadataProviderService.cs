using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Mnema.Common;
using Mnema.Models.DTOs;
using Mnema.Models.DTOs.External;
using Mnema.Models.Enums;
using Mnema.Models.External;
using Mnema.Models.Publication;

namespace Mnema.API.Metadata;

public interface IMetadataProviderService
{
    /// <summary>
    /// Given the search parameters, return the results for the external provider
    /// </summary>
    /// <param name="search"></param>
    /// <param name="paginationParams"></param>
    /// <param name="cancellationToken"></param>
    /// <returns></returns>
    /// <remarks>This may be cached</remarks>
    Task<PagedList<MetadataSearchResult>> Search(MetadataSearchDto search, PaginationParams paginationParams, CancellationToken cancellationToken);

    /// <summary>
    /// Return all known metadata for a given entity from the external provider
    /// </summary>
    /// <param name="externalId"></param>
    /// <param name="metadata"></param>
    /// <param name="cancellationToken"></param>
    /// <returns></returns>
    /// <remarks>It is assumed this is cached</remarks>
    Task<Series?> GetSeries(string externalId, MetadataBag metadata, CancellationToken cancellationToken);

    /// <summary>
    /// Retruns all covers for a given entity from the external provider
    /// </summary>
    /// <param name="externalId"></param>
    /// <param name="cancellationToken"></param>
    /// <returns></returns>
    Task<List<Cover>> GetCovers(string externalId, CancellationToken cancellationToken);
}
