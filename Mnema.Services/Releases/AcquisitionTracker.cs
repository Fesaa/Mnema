using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Mnema.API.Content.Parsing;
using Mnema.API.Content.Releases;
using Mnema.API.Data;
using Mnema.Models.DTOs.Content;
using Mnema.Models.Entities.Content;
using Mnema.Models.Enums;

namespace Mnema.Services.Releases;

internal class AcquisitionTracker(ILogger<AcquisitionTracker> logger, IServiceScopeFactory scopeFactory, IReleaseNameParser nameParser) : IAcquisitionTracker
{
    public async Task Started(AcquiredRelease release, IReadOnlyList<TrackedFile> files)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

            SyncFiles(release, files);

            await unitOfWork.AcquiredReleaseRepository.AddRangeAsync([release]);
            await unitOfWork.CommitAsync(CancellationToken.None);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to add {Title} to the history", release.Title);
        }
    }

    public Task FilesFound(AcquisitionTarget target, IReadOnlyList<TrackedFile> files)
    {
        return Update(target, async (unitOfWork, releases) =>
        {
            var release = Owner(target, releases);

            release.State = AcquisitionState.Pending;
            release.FailureReason = null;
            SyncFiles(release, files);

            if (release.Provider == Provider.Nyaa)
                await ScoreFiles(unitOfWork, release);
        });
    }

    /// <summary>
    /// Files picked by hand have no score yet
    /// </summary>
    private async Task ScoreFiles(IUnitOfWork unitOfWork, AcquiredRelease release)
    {
        var files = release.Files.Where(f => f is { State: AcquiredFileState.Pending, ScoreAtGrab: null }).ToList();
        if (files.Count == 0) return;

        try
        {
            var evaluator = new ReleaseEvaluator(await unitOfWork.ReleaseProfileRepository.GetForSeries(release.MonitoredSeriesId));

            foreach (var file in files)
            {
                var evaluation = evaluator.Evaluate(new ReleaseSubject(nameParser, file.FileName, release.Title, file.FileSize));
                file.ScoreAtGrab = evaluation.Verdict == ReleaseVerdict.Rejected ? null : evaluation.Score;
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to score the files of {Title}", release.Title);
        }
    }

    public Task Finished(AcquisitionTarget target, IReadOnlyList<TrackedFile> files, string? error = null,
        IReadOnlyList<string>? removedPaths = null)
    {
        return Update(target, async (unitOfWork, releases) =>
        {
            var owner = Owner(target, releases);
            var filesByRelease = files.ToLookup(f => releases.FirstOrDefault(r => r.ReleaseId == f.ReleaseId) ?? owner);

            foreach (var release in releases)
            {
                var releaseFiles = filesByRelease[release].ToList();
                SyncFiles(release, releaseFiles);

                // The download was already running when this release was found
                if (releaseFiles.Count == 0 && release != owner && error == null)
                {
                    release.State = AcquisitionState.Cancelled;
                    release.FailureReason = "Not part of the download that was already running";
                    continue;
                }

                // All chapters may have ended up at the release that has them as their id
                if (releaseFiles.Count == 0 && files.Count > 0)
                    releaseFiles = files.ToList();

                (release.State, release.FailureReason) = Outcome(releaseFiles, error);
                release.ImportedUtc = release.State == AcquisitionState.Imported ? DateTime.UtcNow : null;
            }

            // Expected from the feed, but not part of the download
            foreach (var file in releases.SelectMany(r => r.Files).Where(f => f.State == AcquiredFileState.Pending))
            {
                file.State = AcquiredFileState.Skipped;
            }

            var replacedPaths = files
                .Where(f => f.State == AcquiredFileState.Imported)
                .Select(f => f.ImportedPath)
                .OfType<string>()
                .Concat(removedPaths ?? [])
                .Distinct()
                .ToList();

            await unitOfWork.AcquiredReleaseRepository.MarkSuperseded(replacedPaths, releases.Select(r => r.Id).ToList());

            // The files have to be saved before chapters can link to them
            await unitOfWork.CommitAsync(CancellationToken.None);
            await unitOfWork.AcquiredReleaseRepository.LinkChapters(replacedPaths);
        });
    }

    public Task Failed(AcquisitionTarget target, string reason)
    {
        return Stop(target, AcquisitionState.Failed, AcquiredFileState.Failed, reason);
    }

    public Task Cancelled(AcquisitionTarget target, string reason)
    {
        return Stop(target, AcquisitionState.Cancelled, AcquiredFileState.Skipped, reason);
    }

    public async Task FailInterrupted(DateTime startedUtc)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

            await unitOfWork.AcquiredReleaseRepository.FailInterrupted(startedUtc, "Mnema restarted before this finished");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to update releases that were interrupted by a restart");
        }
    }

    public async Task RemoveLostTorrents()
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

            var removed = await unitOfWork.AcquiredReleaseRepository.DeleteLostTorrents();
            if (removed > 0)
            {
                logger.LogWarning("Removed {Count} torrent releases from the history, they were still queued when Mnema stopped", removed);
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to remove torrent releases that were lost by a restart");
        }
    }

    private Task Stop(AcquisitionTarget target, AcquisitionState state, AcquiredFileState fileState, string reason)
    {
        return Update(target, (_, releases) =>
        {
            foreach (var release in releases)
            {
                release.State = state;
                release.FailureReason = reason;

                foreach (var file in release.Files.Where(f => f.State == AcquiredFileState.Pending))
                {
                    file.State = fileState;
                }
            }

            return Task.CompletedTask;
        });
    }

    private async Task Update(AcquisitionTarget target, Func<IUnitOfWork, List<AcquiredRelease>, Task> update)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

            var releases = await unitOfWork.AcquiredReleaseRepository.GetForDownload(target);
            // Removed from the history
            if (releases.Count == 0) return;

            await update(unitOfWork, releases);
            await unitOfWork.CommitAsync(CancellationToken.None);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to update the acquired release for {Provider} - {ExternalId}", target.Provider, target.ExternalId);
        }
    }

    private static AcquiredRelease Owner(AcquisitionTarget target, List<AcquiredRelease> releases)
    {
        return releases.FirstOrDefault(r => r.Id == target.ReleaseId) ?? releases[0];
    }

    private static (AcquisitionState, string?) Outcome(List<TrackedFile> files, string? error)
    {
        var imported = files.Count(f => f.State == AcquiredFileState.Imported);
        var failed = files.Count(f => f.State == AcquiredFileState.Failed);

        if (imported > 0 && failed == 0) return (AcquisitionState.Imported, null);
        if (error != null) return (AcquisitionState.Failed, error);
        if (imported > 0) return (AcquisitionState.Imported, $"{failed} of {imported + failed} files could not be imported");
        if (failed > 0) return (AcquisitionState.Failed, "The files could not be imported");
        if (files.Count > 0) return (AcquisitionState.Failed, "No file matched a monitored volume, or the library already has a better one");

        return (AcquisitionState.Failed, "Nothing was downloaded");
    }

    private static void SyncFiles(AcquiredRelease release, IEnumerable<TrackedFile> files)
    {
        var existing = release.Files.ToDictionary(f => f.SourcePath);

        foreach (var file in files)
        {
            if (!existing.TryGetValue(file.SourcePath, out var entity))
            {
                entity = new AcquiredFile
                {
                    FileName = file.FileName,
                    SourcePath = file.SourcePath,
                    State = file.State,
                };
                existing[file.SourcePath] = entity;
                release.Files.Add(entity);
            }

            entity.FileSize = file.FileSize;
            entity.VolumeMarker = file.VolumeMarker;
            entity.ChapterMarker = file.ChapterMarker;
            entity.State = file.State;
            entity.ImportedPath = file.ImportedPath;
        }
    }
}
