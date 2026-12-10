using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Mnema.Models.Entities.Content;
using Mnema.Models.External;

namespace Mnema.API.Content.Parsing;

public interface IChapterCombineService
{
    Task<ChapterCombineResult> Combine(MonitoredSeries series, IReadOnlyList<MonitoredChapter> chapters,
        CancellationToken cancellationToken = default);
}

public sealed record ChapterCombineResult(string FilePath, ComicInfo ComicInfo);
