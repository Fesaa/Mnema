using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Mnema.Models.DTOs.Content;
using Mnema.Models.Entities.Content;

namespace Mnema.API.Content.Releases;

public interface IReleaseHandler
{
    Task<ReleaseHandlerResult> Handle(IReadOnlyList<FeedRelease> releases, IReadOnlyList<MonitoredSeriesSlimDto> series, AcquisitionOrigin origin, Action<int>? onRelease, CancellationToken cancellationToken);
}

public sealed record ReleaseHandlerResult(int Started, int Failed);
