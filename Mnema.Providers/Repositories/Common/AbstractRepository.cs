using System.Collections.Generic;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Caching.Distributed;
using Mnema.API.Content.Providers;
using Mnema.Common;
using Mnema.Common.Exceptions;
using Mnema.Common.Extensions;
using Mnema.Models.DTOs.Content;
using Mnema.Models.DTOs.UI;
using Mnema.Models.Entities.Content;
using Mnema.Models.Publication;

namespace Mnema.Providers.Common;

public abstract class AbstractRepository(IDistributedCache cache): IRepository
{
    protected abstract HttpClient Client { get; }

    protected async Task<JsonAccessor> GetAsync(string url, CancellationToken cancellationToken)
    {
        var response = await Client.GetCachedStringAsync(url, cache, cancellationToken: cancellationToken);
        if (response.IsErr)
            throw new MnemaException(response.Error, "errors.providers.data-failed", response.Error?.Message);

        return new JsonAccessor(response.Unwrap());
    }

    protected Task<JsonAccessor> PostAsync(string url, object json, CancellationToken cancellationToken, JsonSerializerOptions? options = null)
    {
        return PostAsync(url, JsonSerializer.Serialize(json, options), cancellationToken);
    }

    private async Task<JsonAccessor> PostAsync(string url, string json, CancellationToken cancellationToken)
    {
        var content = new StringContent(json, Encoding.UTF8, "application/json");

        var response = await Client.PostResultASync(url, content, cancellationToken: cancellationToken);
        if (response.IsErr)
            throw new MnemaException(response.Error, "errors.providers.data-failed", response.Error?.Message);

        return new JsonAccessor(response.Unwrap());
    }

    public abstract Task<PagedList<SearchResult>> Search(SearchRequest request, PaginationParams pagination,
        CancellationToken cancellationToken);

    public abstract Task<IList<FeedRelease>> GetRecentlyUpdated(CancellationToken cancellationToken);

    public abstract Task<List<FormFieldDefinition>> DownloadMetadata(CancellationToken cancellationToken);

    public abstract Task<List<FormFieldDefinition>> Modifiers(CancellationToken cancellationToken);

    public abstract Task<Series> SeriesInfo(DownloadRequestDto request, CancellationToken cancellationToken);

    public abstract Task<IList<DownloadUrl>> ChapterUrls(MetadataBag metadata, Chapter chapter,
        CancellationToken cancellationToken);
}
