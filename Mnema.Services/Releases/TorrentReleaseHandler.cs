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
using Mnema.API.Metrics;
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
    IReleaseNameParser nameParser,
    TorrentReleaseInspector inspector,
    ReleaseDownloader releaseDownloader,
    ReleaseMetrics releaseMetrics) : IReleaseHandler, IManualReleaseHandler
{
    private sealed record PreparedProfile(Guid? Id, ReleaseEvaluator Evaluator);

    private sealed record Candidate(MonitoredSeriesSlimDto Series, MetadataBag Metadata, HashSet<string> Titles, PreparedProfile Profile, AcquisitionOrigin Origin)
    {
        public HashSet<(string Volume, string Chapter)> Claimed { get; } = [];
    }

    private sealed record ScoredFile(TorrentFile File, ParseResult Parsed, (string Volume, string Chapter) Claim, int Score, bool IsUpgrade);

    /// <summary>
    /// A release with the files that can be downloaded for a series
    /// </summary>
    private sealed record Option(FeedRelease Release, Candidate Candidate, List<ScoredFile> Files)
    {
        public int Coverage { get; } = Files.Select(f => f.Claim).Distinct().Count();
    }

    public async Task<ReleaseHandlerResult> Handle(IReadOnlyList<FeedRelease> releases, IReadOnlyList<MonitoredSeriesSlimDto> series,
        AcquisitionOrigin origin, Action<int>? onRelease, CancellationToken cancellationToken)
    {
        var candidates = await CreateCandidates(series, origin, cancellationToken);

        List<Option> options = [];
        var failed = 0;
        var matched = 0;

        for (var i = 0; i < releases.Count; i++)
        {
            var release = releases[i];
            onRelease?.Invoke(i);

            try
            {
                var opened = await OpenMatching(release, candidates, origin, cancellationToken);
                if (opened.Exists(o => o.Item2.Count > 0)) matched++;

                foreach (var (torrent, matches) in opened)
                {
                    if (FindOption(torrent, matches) is { } option)
                        options.Add(option);
                }
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                logger.LogWarning(ex, "Failed to process {Title}, trying again next run", release.ReleaseName);
                failed++;
            }
        }

        logger.Log(MatchLogLevel(origin), "{Matched} of {Total} releases match a series on title, {Options} have files to download",
            matched, releases.Count, options.Count);

        var (started, failedDownloads) = await DownloadBest(options, cancellationToken);

        return new ReleaseHandlerResult(started, failed + failedDownloads);
    }

    public async Task<OpenedReleasesDto> Open(IReadOnlyList<FeedRelease> releases, MonitoredSeriesSlimDto series, CancellationToken cancellationToken)
    {
        var candidates = await CreateCandidates([series], AcquisitionOrigin.Manual, cancellationToken);

        List<OpenedReleaseDto> opened = [];
        var failed = 0;

        foreach (var release in releases)
        {
            try
            {
                if (await OpenManual(release, candidates, cancellationToken) is { } option)
                {
                    opened.Add(new OpenedReleaseDto { Release = release, Files = [.. option.Files.Select(ToDto)] });
                }
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                logger.LogWarning(ex, "Failed to open {Title}", release.ReleaseName);
                failed++;
            }
        }

        return new OpenedReleasesDto(opened, failed);
    }

    public async Task<ReleaseHandlerResult> Download(IReadOnlyList<DownloadReleaseDto> downloads, MonitoredSeriesSlimDto series, CancellationToken cancellationToken)
    {
        var candidates = await CreateCandidates([series], AcquisitionOrigin.Manual, cancellationToken);

        List<Option> options = [];
        foreach (var download in downloads)
        {
            if (await OpenManual(download.Release, candidates, cancellationToken) is { } option)
            {
                options.Add(new Option(option.Release, option.Candidate,
                    [.. option.Files.Where(f => download.Paths.Contains(f.File.FilePath))]));
            }
        }

        var (started, _) = await DownloadBest(options, cancellationToken);

        return new ReleaseHandlerResult(started, downloads.Count - started);
    }

    private async Task<Option?> OpenManual(FeedRelease release, List<Candidate> candidates, CancellationToken cancellationToken)
    {
        if (await releaseDownloader.IsDownloading(release)) return null;

        if (!release.IsGroupedRelease)
            return MatchTitle(release, candidates).Count == 0 ? null : FindOption(await inspector.Open(release, cancellationToken), candidates);

        var torrents = (await inspector.OpenGrouped(release, cancellationToken))
            .Where(t => MatchTitle(t.Release, candidates).Count > 0)
            .ToList();

        // Files of one series can be split if they use different titles
        return torrents.Count == 0 ? null : FindOption(new TorrentRelease(torrents[0].Release, torrents.SelectMany(t => t.Files).ToList()), candidates);
    }

    private ReleaseFileDto ToDto(ScoredFile file)
    {
        return new ReleaseFileDto
        {
            Path = file.File.FilePath,
            FileName = file.File.FileName,
            Size = file.File.FileSize,
            Volume = parserService.EmptyIfLooseLeafVolume(file.Parsed.VolumeMarker),
            Chapter = parserService.EmptyIfDefaultChapter(file.Parsed.ChapterMarker),
            Claim = $"{file.Claim.Volume}|{file.Claim.Chapter}",
            Score = file.Score,
            IsUpgrade = file.IsUpgrade,
        };
    }

    private async Task<List<Candidate>> CreateCandidates(IReadOnlyList<MonitoredSeriesSlimDto> series, AcquisitionOrigin origin, CancellationToken cancellationToken)
    {
        var profiles = await unitOfWork.ReleaseProfileRepository.GetAll(cancellationToken);
        var defaultProfile = Prepare(profiles.Find(p => p.IsDefault));
        var profilesById = profiles.ToDictionary(p => p.Id, Prepare);

        // An external id links to exact content on the provider, which a torrent feed doesn't have
        var candidates = series
            .Where(s => string.IsNullOrEmpty(s.ExternalId))
            .Select(s => new Candidate(s, s.MetadataForDownloadRequest(), TitlesOf(s, origin),
                s.ReleaseProfileId is { } id ? profilesById.GetValueOrDefault(id, defaultProfile) : defaultProfile,
                origin))
            .ToList();

        await ClaimPendingFiles(candidates, cancellationToken);

        return candidates;
    }

    private static HashSet<string> TitlesOf(MonitoredSeriesSlimDto series, AcquisitionOrigin origin)
    {
        var titles = series.SearchTitles.Select(t => t.NormalizedTitle);

        // This is searched for as well
        if (origin is AcquisitionOrigin.Search or AcquisitionOrigin.Manual)
            titles = titles.Append(series.TitleOverride.OrNonEmpty(series.Title).ToNormalized());

        return titles.Where(t => !string.IsNullOrEmpty(t)).ToHashSet();
    }

    private static PreparedProfile Prepare(ReleaseProfile? profile) => new(profile?.Id, new ReleaseEvaluator(profile));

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
        AcquisitionOrigin origin, CancellationToken cancellationToken)
    {
        if (!release.IsGroupedRelease)
        {
            var matches = MatchTitle(release, candidates);
            return matches.Count == 0 ? [] : [(await inspector.Open(release, cancellationToken), matches)];
        }

        if (candidates.Count == 0) return [];

        var torrents = await inspector.OpenGrouped(release, cancellationToken);
        var newIds = await unitOfWork.AcquiredReleaseRepository
            .FilterReleases(torrents.Select(t => t.Release.ReleaseId).ToList(), origin == AcquisitionOrigin.Search, cancellationToken);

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
    /// Returns the release for the first series that wants something in it
    /// </summary>
    private Option? FindOption(TorrentRelease torrent, List<Candidate> candidates)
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

            var filesOfFormat = files.Where(f => parserService.ParseFormat(f.Item1.FileName) == candidate.Series.Format).ToList();

            var checkedFiles = filesOfFormat
                .Select(f => (File: f.Item1, Parsed: f.Item2, SkipReason: GetSkipReason(candidate, f.Item2, filesOfFormat.Count)))
                .ToList();
            var wanted = checkedFiles.Where(f => f.SkipReason == null).ToList();

            var accepted = wanted
                .Select(f => Score(torrent.Release, candidate, f.File, f.Parsed))
                .WhereNotNull()
                .ToList();

            LogFiles(torrent, candidate, checkedFiles, wanted.Count, accepted.Count);

            if (accepted.Count > 0)
                return new Option(torrent.Release, candidate, accepted);
        }

        return null;
    }

    private static LogLevel MatchLogLevel(AcquisitionOrigin origin)
        => origin is AcquisitionOrigin.Manual or AcquisitionOrigin.Search ? LogLevel.Debug : LogLevel.Trace;

    private void LogFiles(TorrentRelease torrent, Candidate candidate,
        List<(TorrentFile File, ParseResult Parsed, string? SkipReason)> files, int wanted, int accepted)
    {
        var logLevel = MatchLogLevel(candidate.Origin);
        if (!logger.IsEnabled(logLevel)) return;

        var skipped = files
            .Where(f => f.SkipReason != null)
            .GroupBy(f => f.SkipReason)
            .Select(g => $"{g.Key}: {g.Count()}")
            .ToList();

        logger.Log(logLevel,
            "{ReleaseName} matches {Title}: {TotalFiles} files found, {FormatFiles} are {Format}, {WantedFiles} wanted, {AcceptedFiles} accepted by the release profile. Skipped: {Skipped}",
            torrent.Release.ReleaseName, candidate.Series.Title, torrent.Files.Count, files.Count, candidate.Series.Format,
            wanted, accepted, skipped.Count == 0 ? "None" : string.Join(", ", skipped));

        foreach (var (file, _, reason) in files.Where(f => f.SkipReason != null))
        {
            logger.LogTrace("Not downloading {FileName}: {Reason}", file.FileName, reason);
        }
    }

    private ScoredFile? Score(FeedRelease release, Candidate candidate, TorrentFile file, ParseResult parsed)
    {
        var subject = new ReleaseSubject(nameParser, file.FileName, release.ReleaseName, file.FileSize);
        var evaluation = candidate.Profile.Evaluator.Evaluate(subject);

        switch (evaluation.Verdict)
        {
            case ReleaseVerdict.Rejected:
                logger.LogTrace("Not downloading {FileName}: Rejected by {Rule}", file.FileName, evaluation.RejectedBy);
                releaseMetrics.RecordFileDecision(release.Provider, ReleaseMetrics.FileRejected);
                return null;
            case ReleaseVerdict.BelowMinimum:
                logger.LogTrace("Not downloading {FileName}: Score {Score} is below the minimum", file.FileName, evaluation.Score);
                releaseMetrics.RecordFileDecision(release.Provider, ReleaseMetrics.FileBelowMinimum);
                return null;
        }

        var chapter = parserService.FindMatch(candidate.Series.Chapters, parsed);
        var current = chapter is { Status: MonitoredChapterStatus.Available } ? chapter.CurrentFile : null;

        if (current != null)
        {
            var currentEvaluation = candidate.Profile.Evaluator.Evaluate(
                new ReleaseSubject(nameParser, current.FileName, current.ReleaseTitle, current.FileSize));

            if (!candidate.Profile.Evaluator.IsUpgrade(evaluation, currentEvaluation))
            {
                logger.LogTrace("Not downloading {FileName}: Score {Score} is no upgrade for {CurrentFile} with {CurrentScore}",
                    file.FileName, evaluation.Score, current.FileName, currentEvaluation.Score);
                releaseMetrics.RecordFileDecision(release.Provider, ReleaseMetrics.FileNoUpgrade);
                return null;
            }
        }

        return new ScoredFile(file, parsed, ToClaim(candidate, parsed), evaluation.Score, current != null);
    }

    /// <summary>
    /// Downloads every volume and chapter from the release that has the best file for it
    /// </summary>
    private async Task<(int Started, int Failed)> DownloadBest(List<Option> options, CancellationToken cancellationToken)
    {
        var started = 0;
        var failed = 0;
        var remaining = options.ToList();

        // Picked again after every download, if one fails the next best release can take its place
        while (FindBest(remaining) is var (option, files))
        {
            cancellationToken.ThrowIfCancellationRequested();
            remaining.Remove(option);

            var acquiredFiles = files
                .Select(f => new AcquiredFile
                {
                    FileName = f.File.FileName,
                    SourcePath = f.File.FilePath,
                    FileSize = f.File.FileSize,
                    VolumeMarker = f.Parsed.VolumeMarker,
                    ChapterMarker = f.Parsed.ChapterMarker,
                    State = AcquiredFileState.Pending,
                    ScoreAtGrab = f.Score,
                })
                .ToList();

            var candidate = option.Candidate;
            if (!await releaseDownloader.Start(option.Release, candidate.Series, false, acquiredFiles, candidate.Profile.Id,
                    files.Where(f => f.IsUpgrade).Select(f => f.File.FilePath).ToList(),
                    candidate.Origin, cancellationToken))
            {
                failed++;
                continue;
            }

            started++;
            candidate.Claimed.UnionWith(files.Select(f => f.Claim));

            foreach (var file in option.Files)
            {
                var picked = files.Contains(file);
                logger.LogTrace("{Decision} {FileName} for {Title}, with score {Score}",
                    picked ? "Downloading" : "Not downloading", file.File.FileName, candidate.Series.Title, file.Score);
                releaseMetrics.RecordFileDecision(option.Release.Provider, picked ? ReleaseMetrics.FilePicked : ReleaseMetrics.FileOutscored);
            }
        }

        foreach (var option in remaining)
        {
            logger.LogTrace("Not downloading {Title}: Another release is better, or already downloading", option.Release.ReleaseName);
            foreach (var _ in option.Files)
            {
                releaseMetrics.RecordFileDecision(option.Release.Provider, ReleaseMetrics.FileOutscored);
            }
        }

        return (started, failed);
    }

    private (Option Option, List<ScoredFile> Files)? FindBest(List<Option> options)
    {
        // The feed order decides if everything else is the same
        var best = options
            .SelectMany(o => o.Files
                .Where(f => !o.Candidate.Claimed.Contains(f.Claim))
                .GroupBy(f => f.Claim)
                .Select(g => (Option: o, Files: g.ToList(), Score: g.Max(f => f.Score))))
            .GroupBy(x => (x.Option.Candidate.Series.Id, x.Files[0].Claim))
            .Select(g => g
                .OrderByDescending(x => x.Score)
                .ThenByDescending(x => x.Option.Coverage)
                .ThenByDescending(x => x.Option.Release.ReleaseDate)
                .ThenByDescending(x => x.Option.Release.Seeders)
                .First())
            .GroupBy(x => x.Option)
            .FirstOrDefault();

        return best == null ? null : (best.Key, best.SelectMany(x => WithoutDuplicates(x.Files)).ToList());
    }

    /// <summary>
    /// A torrent can have several versions of the same volume or chapter
    /// </summary>
    private IEnumerable<ScoredFile> WithoutDuplicates(List<ScoredFile> files)
    {
        return files
            .GroupBy(f => (parserService.EmptyIfLooseLeafVolume(f.Parsed.VolumeMarker), parserService.EmptyIfDefaultChapter(f.Parsed.ChapterMarker)))
            .SelectMany(g => g.Key is ("", "") ? g : g.OrderByDescending(f => f.Score).Take(1));
    }

    /// <summary>
    /// Why the file should not be downloaded, null if it is wanted
    /// </summary>
    private string? GetSkipReason(Candidate candidate, ParseResult parsed, int fileCount)
    {
        var series = candidate.Series;

        if (parserService.IsChapter(parsed) && !candidate.Metadata.GetKey(RequestConstants.AllowChapterDownloads)) return "Chapter downloads are not allowed";

        var chapter = parserService.FindMatch(series.Chapters, parsed);

        // Without markers, it can only be the volume if there is nothing else in the torrent
        if (chapter != null && fileCount > 1 && HasNoMarkers(parsed)) return "No volume or chapter in the file name";

        if (series.Chapters.Count == 0)
        {
            // Nothing to compare with but the files on disk, these are never upgraded
            if (parserService.FindMatch(series.UnMatchedChapters, parsed) != null) return "Already on disk";
        }
        else if (candidate.Origin == AcquisitionOrigin.Search && !IsMissing(chapter, parsed)) return "Not missing";

        if (chapter?.Status == MonitoredChapterStatus.NotMonitored) return "Not monitored";
        if (chapter?.Status == MonitoredChapterStatus.Available && !CanUpgrade(candidate, chapter, parsed)) return "Cannot be upgraded";

        // Unmatched volumes are kept, the download is added paused so the metadata can be corrected
        if (chapter == null && series.Chapters.Count > 0
            && string.IsNullOrEmpty(parserService.EmptyIfLooseLeafVolume(parsed.VolumeMarker))
            && candidate.Metadata.GetKey(RequestConstants.IgnoreNonMatchedVolumes)) return "Does not match a known volume or chapter";

        return candidate.Claimed.Contains(ToClaim(candidate, parsed)) ? "Already downloading" : null;
    }

    private bool HasNoMarkers(ParseResult parsed)
    {
        return string.IsNullOrEmpty(parserService.EmptyIfLooseLeafVolume(parsed.VolumeMarker))
            && string.IsNullOrEmpty(parserService.EmptyIfDefaultChapter(parsed.ChapterMarker));
    }

    private bool IsMissing(MonitoredChapterSlimDto? chapter, ParseResult parsed)
    {
        if (chapter is not { Status: MonitoredChapterStatus.Missing or MonitoredChapterStatus.Upcoming }) return false;

        // A single chapter can match the volume it's part of, but doesn't complete it
        return !parserService.IsChapter(parsed) || parserService.Covers(parsed, chapter);
    }

    private bool CanUpgrade(Candidate candidate, MonitoredChapterSlimDto chapter, ParseResult parsed)
    {
        return candidate.Profile.Evaluator.UpgradesEnabled
            && chapter.CurrentFile != null
            && parserService.Covers(parsed, chapter.CurrentFile)
            && parserService.CoversFileOf(candidate.Series.Chapters, chapter, parsed);
    }

    private (string, string) ToClaim(Candidate candidate, IHasPositionMarkers item)
    {
        var markers = parserService.FindMatch(candidate.Series.Chapters, item) ?? item;

        return (parserService.EmptyIfLooseLeafVolume(markers.VolumeMarker), parserService.EmptyIfDefaultChapter(markers.ChapterMarker));
    }
}
