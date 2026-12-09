using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Mnema.API.Content;
using Mnema.Common.StringFormatter;
using Mnema.Models.DTOs;
using Mnema.Models.Enums;

namespace Mnema.API.Metadata;

public interface IMangabakaMetadataService : IMetadataProviderService
{
    IStringFormatter<string> NativeLanguageFormatter { get; }

    Task<int?> FindMangabakaSeries(int? aniListId, string? malId, CancellationToken cancellationToken);

    /// <summary>
    /// Looks for the one series that has exactly this title (ignoring case and punctuation) in any language.
    /// This is a guess, only to be used where the user can confirm it.
    /// </summary>
    /// <param name="title"></param>
    /// <param name="contentFormat">Used to choose between series sharing a title (i.e. a manga and its novel)</param>
    /// <param name="cancellationToken"></param>
    /// <returns>The series id, or null if nothing matches or the title is ambiguous</returns>
    Task<int?> FindMangabakaSeriesByTitle(string title, ContentFormat? contentFormat, CancellationToken cancellationToken);

    /// <summary>
    /// Lists all collections of a Mangabaka series, so a specific one can be linked to a monitored series
    /// </summary>
    /// <param name="externalId">The Mangabaka series id</param>
    /// <param name="cancellationToken"></param>
    Task<List<MangabakaCollectionDto>> GetCollections(string externalId, CancellationToken cancellationToken);
}
