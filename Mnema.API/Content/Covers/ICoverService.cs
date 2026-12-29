using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Mnema.Models.Entities.Content;
using Mnema.Models.Enums;
using Mnema.Models.Publication;
using NetVips;

namespace Mnema.API.Content.Covers;

public interface ICoverService
{
    Task<List<Cover>> GetCovers(MonitoredSeries series, CancellationToken cancellationToken = default);

    Task<ArchiveCover?> GetArchiveCover(MonitoredChapter chapter, CancellationToken cancellationToken = default);

    Task UpdateCovers(MonitoredSeries series, IList<MonitoredChapter> chapters, string coverUrl,
        CancellationToken cancellationToken = default);

    /// <param name="style">Picks one of the styles enabled in the preferences when null</param>
    Task<Image> GetFallbackCover(string title, ImageFallbackStyle? style = null,
        CancellationToken cancellationToken = default);
}

public sealed record ArchiveCover(byte[] Data, string Extension);
