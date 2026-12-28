using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Mnema.Models.DTOs.Content;

namespace Mnema.API.Content.Releases;
public interface IManualReleaseHandler
{
    Task<OpenedReleasesDto> Open(IReadOnlyList<FeedRelease> releases, MonitoredSeriesSlimDto series, CancellationToken cancellationToken);
    Task<ReleaseHandlerResult> Download(IReadOnlyList<DownloadReleaseDto> downloads, MonitoredSeriesSlimDto series, CancellationToken cancellationToken);
}
