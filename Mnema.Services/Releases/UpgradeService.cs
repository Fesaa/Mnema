using System;
using System.IO.Abstractions;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Mnema.API.Content.Parsing;
using Mnema.API.Content.Releases;
using Mnema.API.Data;
using Mnema.API.Monitoring;
using Mnema.Common.Exceptions;
using Mnema.Common.Extensions;
using Mnema.Models.DTOs.Content;
using Mnema.Models.Entities.Content;
using Mnema.Models.Enums;
using Mnema.Models.Internal;

namespace Mnema.Services.Releases;

internal class UpgradeService(
    ILogger<UpgradeService> logger,
    IUnitOfWork unitOfWork,
    IReleaseNameParser nameParser,
    IFileSystem fileSystem,
    ApplicationConfiguration configuration) : IUpgradeService
{
    public async Task<bool> MayReplace(Guid acquiredReleaseId, string sourcePath, string libraryPath, CancellationToken cancellationToken = default)
    {
        var release = await unitOfWork.AcquiredReleaseRepository.GetWithFiles(acquiredReleaseId, cancellationToken);
        // Picked by hand, or removed from the history
        if (release is not { Origin: AcquisitionOrigin.Feed or AcquisitionOrigin.Search }) return true;

        var file = release.Files.Find(f => f.SourcePath == sourcePath);
        var current = await unitOfWork.AcquiredReleaseRepository.GetCurrentFile(libraryPath, cancellationToken);
        if (file == null || current == null) return false;

        var evaluator = new ReleaseEvaluator(await unitOfWork.ReleaseProfileRepository.GetForSeries(release.MonitoredSeriesId, cancellationToken));

        var isUpgrade = evaluator.IsUpgrade(
            evaluator.Evaluate(new ReleaseSubject(nameParser, file.FileName, release.Title, file.FileSize)),
            evaluator.Evaluate(new ReleaseSubject(nameParser, current.FileName, current.ReleaseTitle, current.FileSize)));

        if (!isUpgrade)
        {
            logger.LogDebug("{FileName} is no longer better than {LibraryPath}", file.FileName, libraryPath);
        }

        return isUpgrade;
    }

    public async Task AssignOrigin(Guid monitoredSeriesId, AssignOriginDto dto, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(dto.ReleaseName))
            throw new BadRequestException("A release name is required");

        var series = await unitOfWork.MonitoredSeriesRepository.GetById(monitoredSeriesId, MonitoredSeriesIncludes.Chapters, cancellationToken);
        if (series == null) throw new NotFoundException();

        if (series.Provider != Provider.Nyaa)
            throw new BadRequestException("Only files from torrents can be upgraded");

        var chapters = series.Chapters.Where(c => dto.ChapterIds.Contains(c.Id) && !string.IsNullOrEmpty(c.FilePath)).ToList();
        if (chapters.Count == 0 || chapters.Count != dto.ChapterIds.Distinct().Count())
            throw new BadRequestException("Every chapter has to be part of the series, and have a file");

        var id = Guid.NewGuid();
        var release = new AcquiredRelease
        {
            Id = id,
            MonitoredSeriesId = series.Id,
            Provider = Provider.Nyaa,
            ReleaseId = $"assigned-{id}",
            ExternalId = $"assigned-{id}",
            Title = dto.ReleaseName.Trim(),
            Origin = AcquisitionOrigin.Assigned,
            State = AcquisitionState.Imported,
            ImportedUtc = DateTime.UtcNow,
            Files = chapters.GroupBy(c => c.FilePath!).Select(g => ToFile(g.Key, g.First())).ToList(),
        };

        var paths = release.Files.Select(f => f.ImportedPath!).ToList();

        await unitOfWork.AcquiredReleaseRepository.AddRangeAsync([release], cancellationToken);
        await unitOfWork.CommitAsync(cancellationToken);

        await unitOfWork.AcquiredReleaseRepository.MarkSuperseded(paths, [release.Id], cancellationToken);
        await unitOfWork.AcquiredReleaseRepository.LinkChapters(paths, cancellationToken);
    }

    private AcquiredFile ToFile(string path, MonitoredChapter chapter)
    {
        path.EnsureValidUserFilePath();
        var file = fileSystem.FileInfo.New(configuration.FullPath(path));

        return new AcquiredFile
        {
            FileName = fileSystem.Path.GetFileName(path),
            SourcePath = path,
            FileSize = file.Exists ? file.Length : 0,
            VolumeMarker = chapter.VolumeMarker,
            ChapterMarker = chapter.ChapterMarker,
            State = AcquiredFileState.Imported,
            ImportedPath = path,
        };
    }
}
