using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Mnema.Common;
using Mnema.Models.DTOs.Content;
using Mnema.Models.Entities.Content;
using Mnema.Models.Publication;

namespace Mnema.API.Content.Providers;

public interface IRepository: IContentRepository
{

    /// <summary>
    ///     Retrieve series information by id
    /// </summary>
    /// <param name="request"></param>
    /// <param name="cancellationToken"></param>
    /// <returns></returns>
    /// <exception cref="Mnema.Common.Exceptions.MnemaException">If something outside our control fails</exception>
    Task<Series> SeriesInfo(DownloadRequestDto request, CancellationToken cancellationToken);

    /// <summary>
    ///     Retrieve all urls that should be downloaded for a series
    /// </summary>
    /// <param name="metadata"></param>
    /// <param name="chapter"></param>
    /// <param name="cancellationToken"></param>
    /// <returns></returns>
    /// <exception cref="Mnema.Common.Exceptions.MnemaException">If something outside our control fails</exception>
    Task<IList<DownloadUrl>> ChapterUrls(MetadataBag metadata, Chapter chapter, CancellationToken cancellationToken);
}

public sealed record DownloadUrl(string Url, string FallbackUrl, string Format = "");
