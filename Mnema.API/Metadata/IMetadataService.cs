using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Mnema.Models.DTOs;
using Mnema.Models.DTOs.Content;
using Mnema.Models.Entities;
using Mnema.Models.External;
using Mnema.Models.Publication;

namespace Mnema.API.Metadata;

public interface IMetadataService
{
    /// <summary>
    /// Construct the comicinfo with the given data
    /// </summary>
    /// <param name="preferences"></param>
    /// <param name="request"></param>
    /// <param name="title"></param>
    /// <param name="series"></param>
    /// <param name="chapter"></param>
    /// <param name="note"></param>
    /// <returns></returns>
    ComicInfo? CreateComicInfo(Preferences preferences, DownloadRequestDto request, string title, Series? series, Chapter? chapter, string? note = null);

    (List<string> Genres, List<string> Tags) GenerateGenreAndTagLists(Preferences preferences, List<Tag> allTags, bool applyBlackAndWhiteLists = true);

    AgeRating? GetAgeRating(Preferences preferences, List<Tag> inputTags);

    ComicInfo? ParseComicInfoFromFile(string file);

    Task WriteComicInfo(ComicInfo comicInfo, string filePath, CancellationToken cancellationToken);
}
