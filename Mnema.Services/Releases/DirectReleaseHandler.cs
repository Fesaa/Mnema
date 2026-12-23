using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Mnema.API.Content.Releases;
using Mnema.Models.DTOs.Content;
using Mnema.Models.Entities.Content;

namespace Mnema.Services.Releases;

internal class DirectReleaseHandler(ReleaseDownloader releaseDownloader) : IReleaseHandler
{
    public async Task<ReleaseHandlerResult> Handle(IReadOnlyList<FeedRelease> releases, IReadOnlyList<MonitoredSeriesSlimDto> series,
        bool automaticSearch, Action<int>? onRelease, CancellationToken cancellationToken)
    {
        var remainingSeries = series.Where(s => !string.IsNullOrEmpty(s.ExternalId)).ToList();
        HashSet<string> startedContent = [];

        var started = 0;
        var failed = 0;

        for (var i = 0; i < releases.Count; i++)
        {
            var release = releases[i];
            onRelease?.Invoke(i);

            var match = remainingSeries.FirstOrDefault(s => s.ExternalId == release.ContentId);
            if (match == null) continue;

            var chapter = match.Chapters.FirstOrDefault(c => c.ExternalId == release.ReleaseId);
            if (chapter?.Status == MonitoredChapterStatus.NotMonitored) continue;

            if (await releaseDownloader.Start(release, match, startedContent.Contains(match.ExternalId), null, null, null, AcquisitionOrigin.Feed, cancellationToken))
            {
                startedContent.Add(match.ExternalId);
                remainingSeries.Remove(match);
                started++;
            }
            else
            {
                failed++;
            }
        }

        return new ReleaseHandlerResult(started, failed);
    }
}
