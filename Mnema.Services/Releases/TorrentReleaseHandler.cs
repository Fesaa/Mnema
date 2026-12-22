using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Mnema.API.Content.Parsing;
using Mnema.API.Content.Releases;
using Mnema.API.Content.Scanning;
using Mnema.API.Data;
using Mnema.API.Monitoring;
using Mnema.Common;
using Mnema.Common.Extensions;
using Mnema.Models.DTOs.Content;
using Mnema.Models.Entities.Content;
using Mnema.Models.Enums;
using Mnema.Models.Publication;

namespace Mnema.Services.Releases;

internal class TorrentReleaseHandler(
    ILogger<TorrentReleaseHandler> logger,
    IUnitOfWork unitOfWork,
    IParserService parserService,
    TorrentReleaseInspector inspector,
    ReleaseDownloader releaseDownloader) : IReleaseHandler
{
    private sealed record Candidate(MonitoredSeriesSlimDto Series, MetadataBag Metadata, HashSet<string> Titles)
    {
        public HashSet<(string Volume, string Chapter)> Claimed { get; } = [];
    }

    public async Task<ReleaseHandlerResult> Handle(IReadOnlyList<FeedRelease> releases, IReadOnlyList<MonitoredSeriesSlimDto> series,
        Action<int>? onRelease, CancellationToken cancellationToken)
    {
        // An external id links to exact content on the provider, which a torrent feed doesn't have
        var candidates = series
            .Where(s => string.IsNullOrEmpty(s.ExternalId))
            .Select(s => new Candidate(s, s.MetadataForDownloadRequest(), s.SearchTitles.Select(t => t.NormalizedTitle).ToHashSet()))
            .ToList();

        await ClaimPendingFiles(candidates, cancellationToken);

        var started = 0;
        var failed = 0;

        for (var i = 0; i < releases.Count; i++)
        {
            var release = releases[i];
            onRelease?.Invoke(i);

            try
            {
                foreach (var (torrent, matches) in await OpenMatching(release, candidates, cancellationToken))
                {
                    switch (await Download(torrent, matches, cancellationToken))
                    {
                        case true: started++; break;
                        case false: failed++; break;
                    }
                }
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                logger.LogWarning(ex, "Failed to process {Title}, trying again next run", release.ReleaseName);
                failed++;
            }
        }

        return new ReleaseHandlerResult(started, failed);
    }

    private async Task ClaimPendingFiles(List<Candidate> candidates, CancellationToken cancellationToken)
    {
        var pendingFiles = (await unitOfWork.AcquiredReleaseRepository
                .GetPendingFiles(candidates.Select(c => c.Series.Id).ToList(), cancellationToken))
            .ToLookup(f => f.MonitoredSeriesId);

        foreach (var candidate in candidates)
        {
            candidate.Claimed.UnionWith(pendingFiles[candidate.Series.Id].Select(f => ToClaim(candidate, f)));
        }
    }

    private async Task<List<(TorrentRelease, List<Candidate>)>> OpenMatching(FeedRelease release, List<Candidate> candidates,
        CancellationToken cancellationToken)
    {
        if (!release.IsGroupedRelease)
        {
            var matches = MatchTitle(release, candidates);
            return matches.Count == 0 ? [] : [(await inspector.Open(release, cancellationToken), matches)];
        }

        if (candidates.Count == 0) return [];

        var torrents = await inspector.OpenGrouped(release, cancellationToken);
        var newIds = await unitOfWork.AcquiredReleaseRepository
            .FilterReleases(torrents.Select(t => t.Release.ReleaseId).ToList(), cancellationToken);

        return torrents
            .Where(t => newIds.Contains(t.Release.ReleaseId))
            .Select(t => (t, MatchTitle(t.Release, candidates)))
            .ToList();
    }

    private List<Candidate> MatchTitle(FeedRelease release, List<Candidate> candidates)
    {
        var name = release.ContentName.OrNonEmpty(release.ReleaseName);
        var titlesByFormat = new Dictionary<ContentFormat, List<string>>();

        return candidates.Where(c =>
        {
            if (!titlesByFormat.TryGetValue(c.Series.ContentFormat, out var titles))
            {
                titles = parserService.FullParse(name, c.Series.ContentFormat).Series
                    .Select(s => s.ToNormalized())
                    .ToList();
                titlesByFormat[c.Series.ContentFormat] = titles;
            }

            return titles.Any(c.Titles.Contains);
        }).ToList();
    }

    /// <summary>
    /// Downloads the release for the first series that wants something in it
    /// </summary>
    /// <returns>Null if no series does, false if the download could not be started</returns>
    private async Task<bool?> Download(TorrentRelease torrent, List<Candidate> candidates, CancellationToken cancellationToken)
    {
        var filesByFormat = new Dictionary<ContentFormat, List<(TorrentFile, ParseResult)>>();

        foreach (var candidate in candidates)
        {
            if (!filesByFormat.TryGetValue(candidate.Series.ContentFormat, out var files))
            {
                files = torrent.Files
                    .Select(f => (f, parserService.FullParse(f.FileName, candidate.Series.ContentFormat)))
                    .ToList();
                filesByFormat[candidate.Series.ContentFormat] = files;
            }

            var wanted = files.Where(f => IsWanted(candidate, f.Item1, f.Item2)).ToList();
            if (wanted.Count == 0) continue;

            var acquiredFiles = wanted
                .Select(f => new AcquiredFile
                {
                    FileName = f.Item1.FileName,
                    SourcePath = f.Item1.FilePath,
                    FileSize = f.Item1.FileSize,
                    VolumeMarker = f.Item2.VolumeMarker,
                    ChapterMarker = f.Item2.ChapterMarker,
                    State = AcquiredFileState.Pending,
                })
                .ToList();

            if (!await releaseDownloader.Start(torrent.Release, candidate.Series, false, acquiredFiles, cancellationToken))
                return false;

            candidate.Claimed.UnionWith(wanted.Select(f => ToClaim(candidate, f.Item2)));
            return true;
        }

        return null;
    }

    private bool IsWanted(Candidate candidate, TorrentFile file, ParseResult parsed)
    {
        var series = candidate.Series;

        if (parserService.ParseFormat(file.FileName) != series.Format) return false;

        if (parserService.IsChapter(parsed) && !candidate.Metadata.GetKey(RequestConstants.AllowChapterDownloads)) return false;

        var chapter = parserService.FindMatch(series.Chapters, parsed);
        if (chapter?.Status is MonitoredChapterStatus.Available or MonitoredChapterStatus.NotMonitored) return false;

        // Unmatched volumes are kept, the download is added paused so the metadata can be corrected
        if (chapter == null && series.Chapters.Count > 0
            && string.IsNullOrEmpty(parserService.EmptyIfLooseLeafVolume(parsed.VolumeMarker))
            && candidate.Metadata.GetKey(RequestConstants.IgnoreNonMatchedVolumes)) return false;

        return !candidate.Claimed.Contains(ToClaim(candidate, parsed));
    }

    private (string, string) ToClaim(Candidate candidate, IHasPositionMarkers item)
    {
        var markers = parserService.FindMatch(candidate.Series.Chapters, item) ?? item;

        return (parserService.EmptyIfLooseLeafVolume(markers.VolumeMarker), parserService.EmptyIfDefaultChapter(markers.ChapterMarker));
    }
}
