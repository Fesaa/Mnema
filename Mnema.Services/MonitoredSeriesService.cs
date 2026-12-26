using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Abstractions;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Hangfire;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Mnema.API.Activities;
using Mnema.API.Connections;
using Mnema.API.Content.Downloads;
using Mnema.API.Content.Parsing;
using Mnema.API.Content.Providers;
using Mnema.API.Content.Scanning;
using Mnema.API.Data;
using Mnema.API.Metadata;
using Mnema.API.Monitoring;
using Mnema.API.Notifications;
using Mnema.API.Scheduling;
using Mnema.Common;
using Mnema.Common.Exceptions;
using Mnema.Common.Extensions;
using Mnema.Common.Helpers;
using Mnema.Integrations.Kavita;
using Mnema.Integrations.Kavita.Client;
using Mnema.Models.DTOs.Content;
using Mnema.Models.DTOs.UI;
using Mnema.Models.Entities;
using Mnema.Models.Entities.Content;
using Mnema.Models.Enums;
using Mnema.Models.External;
using Mnema.Models.Internal;
using Mnema.Models.Publication;
using Mnema.Services.Scheduled;

namespace Mnema.Services;

public class MonitoredSeriesService(
    ILogger<MonitoredSeriesService> logger,
    IScannerService scannerService,
    IParserService parserService,
    IDownloadService downloadService,
    IMetadataResolver metadataResolver,
    ApplicationConfiguration configuration,
    IUnitOfWork unitOfWork,
    IServiceProvider serviceProvider,
    IMessageService messageService,
    IConnectionService connectionService,
    IMetadataService metadataService,
    INamingService namingService,
    IChapterCombineService chapterCombineService,
    IFileSystem fileSystem,
    IKavitaApiClientFactory kavitaApiClientFactory,
    IActivityService activityService,
    IBackgroundJobClient backgroundJobClient
): IMonitoredSeriesService
{
    public async Task UpdateMonitoredSeries(CreateOrUpdateMonitoredSeriesDto dto, CancellationToken cancellationToken = default)
    {
        var series = await unitOfWork.MonitoredSeriesRepository.GetById(dto.Id, MonitoredSeriesIncludes.Chapters, cancellationToken);
        if (series == null) throw new NotFoundException();

        if (await unitOfWork.MonitoredSeriesRepository.CheckDuplicateSeries(series.Id, dto, cancellationToken))
        {
            throw new BadRequestException("You cannot monitor the same series twice (External Ids or Valid Titles)");
        }

        dto.Metadata.Validate(RequestConstants.DirectoryOverwrite);
        await ValidateReleaseProfile(dto, cancellationToken);

        series.Title = dto.Title;
        series.BaseDir = dto.BaseDir;
        series.Provider = dto.Provider;
        series.ContentFormat = dto.ContentFormat;
        series.Format = dto.Format;
        series.ReleaseProfileId = dto.ReleaseProfileId;
        series.SearchTitles = [.. dto.ValidTitles.Select(t => new SearchTitle { Title = t })];
        series.TitleOverride = dto.TitleOverride;
        series.HardcoverId = dto.HardcoverId;
        series.MangaBakaId = dto.MangaBakaId;
        series.MangaBakaCollectionId = dto.MangaBakaCollectionId;
        series.ExternalId = dto.ExternalId;
        series.Metadata = dto.Metadata;

        unitOfWork.MonitoredSeriesRepository.Update(series);

        await unitOfWork.CommitAsync(cancellationToken);

        BackgroundJob.Enqueue(() => RefreshMetadata(series.Id, CancellationToken.None));
    }

    public async Task<Guid> CreateMonitoredSeries(CreateOrUpdateMonitoredSeriesDto dto, CancellationToken cancellationToken = default)
    {
        if (await unitOfWork.MonitoredSeriesRepository.CheckDuplicateSeries(null, dto, cancellationToken))
        {
            throw new BadRequestException("You cannot monitor the same series twice (External Ids or Valid Titles)");
        }

        dto.Metadata.Validate(RequestConstants.DirectoryOverwrite);
        await ValidateReleaseProfile(dto, cancellationToken);

        var series = NewSeries(dto);

        unitOfWork.MonitoredSeriesRepository.Add(series);
        await unitOfWork.CommitAsync(cancellationToken);

        // One job instead of Enqueue + ContinueJobWith: creating continuations blocked the request for ~1s each
        BackgroundJob.Enqueue(() => SetupNewSeries(series.Id, dto.SearchForMissing, CancellationToken.None));

        return series.Id;
    }

    private async Task ValidateReleaseProfile(CreateOrUpdateMonitoredSeriesDto dto, CancellationToken cancellationToken)
    {
        if (dto.ReleaseProfileId is { } id && !await unitOfWork.ReleaseProfileRepository.Exists(id, cancellationToken))
            throw new BadRequestException("The release profile does not exist");
    }

    private static MonitoredSeries NewSeries(CreateOrUpdateMonitoredSeriesDto dto)
    {
        return new MonitoredSeries
        {
            Title = dto.Title,
            BaseDir = dto.BaseDir,
            Provider = dto.Provider,
            ContentFormat = dto.ContentFormat,
            Format = dto.Format,
            ReleaseProfileId = dto.ReleaseProfileId,
            HardcoverId = dto.HardcoverId,
            MangaBakaId = dto.MangaBakaId,
            MangaBakaCollectionId = dto.MangaBakaCollectionId,
            ExternalId = dto.ExternalId,
            Metadata = dto.Metadata,
            TitleOverride = dto.TitleOverride,
            SearchTitles = [.. dto.ValidTitles.Select(t => new SearchTitle { Title = t })],
            Summary = string.Empty,
            Chapters = [],
        };
    }

    public async Task<List<CreateMonitoredSeriesResult>> CreateMonitoredSeries(IReadOnlyList<CreateOrUpdateMonitoredSeriesDto> dtos, CancellationToken cancellationToken = default)
    {
        var repository = unitOfWork.MonitoredSeriesRepository;

        var externalIds = await repository.GetMonitoredExternalIds(dtos.Select(d => d.ExternalId).Where(id => !string.IsNullOrEmpty(id)).Distinct(), cancellationToken);
        var titles = await repository.GetMonitoredTitles(dtos.SelectMany(d => d.ValidTitles).Select(t => t.ToNormalized()).Distinct(), cancellationToken);

        var created = new List<(MonitoredSeries? Series, bool SearchForMissing, CreateMonitoredSeriesFailure? Failure)>(dtos.Count);
        foreach (var dto in dtos)
        {
            var normalized = dto.ValidTitles.Select(t => t.ToNormalized()).ToList();

            var duplicate = !string.IsNullOrEmpty(dto.ExternalId)
                ? externalIds.Contains(dto.ExternalId)
                : normalized.Any(t => titles.Contains((dto.Format, t)));

            if (duplicate)
            {
                created.Add((null, false, CreateMonitoredSeriesFailure.Duplicate));
                continue;
            }

            if (!HasValidMetadata(dto))
            {
                created.Add((null, false, CreateMonitoredSeriesFailure.InvalidMetadata));
                continue;
            }

            if (!string.IsNullOrEmpty(dto.ExternalId))
            {
                externalIds.Add(dto.ExternalId);
            }

            foreach (var title in normalized)
            {
                titles.Add((dto.Format, title));
            }

            var series = NewSeries(dto);
            repository.Add(series);
            created.Add((series, dto.SearchForMissing, null));
        }

        await unitOfWork.CommitAsync(cancellationToken);

        foreach (var (series, searchForMissing, _) in created)
        {
            if (series == null) continue;

            BackgroundJob.Enqueue(() => SetupNewSeries(series.Id, searchForMissing, CancellationToken.None));
        }

        return [.. created.Select(c => c.Series is { } series
            ? CreateMonitoredSeriesResult.Created(series.Id)
            : CreateMonitoredSeriesResult.Failed(c.Failure!.Value))];
    }

    private bool HasValidMetadata(CreateOrUpdateMonitoredSeriesDto dto)
    {
        try
        {
            dto.Metadata.Validate(RequestConstants.DirectoryOverwrite);
            return true;
        }
        catch (BadRequestException ex)
        {
            logger.LogWarning(ex, "Not creating {Title}, its metadata is invalid", dto.Title);
            return false;
        }
    }

    [AutomaticRetry(Attempts = 1)]
    public async Task SetupNewSeries(Guid id, bool searchForMissing, CancellationToken ct = default)
    {
        var series = await unitOfWork.MonitoredSeriesRepository.GetById(id, MonitoredSeriesIncludes.Chapters, ct);
        if (series == null) return;

        await RefreshMetadata(series, true, ct);
        await connectionService.CommunicateSeriesMonitored(id, ct);

        if (!string.IsNullOrEmpty(series.ExternalId))
        {
            await StartDownload(id, true, ct);
        }
        else if (searchForMissing && CanSearchForMissing(series.Provider, series.ExternalId))
        {
            await SearchForMissing(id, ct: ct);
        }
    }

    public async Task UpdateFileMetadata(Guid id, string file, FileMetadataDto metadata, CancellationToken cancellationToken)
    {
        file.EnsureValidUserFilePath();

        var path = configuration.FullPath(file);

        var series = await unitOfWork.MonitoredSeriesRepository.GetById(id, MonitoredSeriesIncludes.Chapters, cancellationToken);
        if (series == null) throw new NotFoundException();

        if (string.IsNullOrEmpty(series.TitleOverride))
            throw new BadRequestException("Monitored series requires a title override to support metadata changes");

        var preferences = await unitOfWork.SettingsRepository.GetPreferencesAsync(cancellationToken);

        var ci = metadataService.ParseComicInfoFromFile(path) ?? new ComicInfo();

        ci.Title = metadata.Title;
        ci.Summary = metadata.Summary;

        var allTags = metadata.Tags
            .Select(t => new Tag(t, false))
            .Concat(metadata.Genres.Select(g => new Tag(g, true)))
            .ToList();

        var (genres, tags) = metadataService.GenerateGenreAndTagLists(preferences, allTags);
        ci.Tags = string.Join(",", tags);
        ci.Genre = string.Join(",", genres);

        var tagAgeRating = metadataService.GetAgeRating(preferences, allTags);
        if (tagAgeRating == null || tagAgeRating < metadata.AgeRating)
        {
            tagAgeRating = metadata.AgeRating;
        }

        ci.AgeRating = tagAgeRating.Value;

        ci.Web = string.Join(",", metadata.WebLinks.Select(l => l.Url));
        ci.Writer = string.Join(",", metadata.Writers);
        ci.Colorist = string.Join(",", metadata.Colorists);
        ci.Letterer = string.Join(",", metadata.Letterers);
        ci.Translator = string.Join(",", metadata.Translators);
        ci.Publisher = string.Join(",", metadata.Publishers);

        ci.Isbn = metadata.Isbn;
        ci.Count = metadata.Count;

        if (ci.Volume != metadata.Volume || ci.Number != metadata.Chapter)
        {
            ci.Volume = metadata.Volume;
            ci.Number = metadata.Chapter;

            var fileName = namingService.GetChapterFileName(preferences, series.TitleOverride, new Chapter
            {
                Id = string.Empty,
                Title = ci.Title,
                VolumeMarker = ci.Volume,
                ChapterMarker = ci.Number,
            }, series.ContentFormat);

            var directory = fileSystem.Path.GetDirectoryName(path);
            var fileExtension = fileSystem.Path.GetExtension(path);
            if (string.IsNullOrEmpty(directory))
                throw new MnemaException($"Could not determine directory for file {path}");
            if (string.IsNullOrEmpty(fileExtension))
                throw new MnemaException($"Could not determine file extension for file {path}");

            var newPath = fileSystem.Path.Combine(directory, fileName) + fileExtension;
            // The generated name may match the current one even when ComicInfo differs
            if (!string.Equals(newPath, path, StringComparison.Ordinal))
            {
                if (fileSystem.File.Exists(newPath))
                    throw new BadRequestException($"File already exists: {newPath}");

                fileSystem.File.Move(path, newPath);
                await unitOfWork.AcquiredReleaseRepository.UpdateImportedPath(
                    configuration.UserPath(path), configuration.UserPath(newPath), cancellationToken);
                path = newPath;
            }
        }

        await metadataService.WriteComicInfo(ci, path, cancellationToken);

        BackgroundJob.Enqueue(() => RefreshMetadata(series.Id, CancellationToken.None));
    }

    public async Task<UpdateFilesMetadataResultDto> UpdateAllFileMetadata(Guid id, CancellationToken ct = default)
    {
        var series = await unitOfWork.MonitoredSeriesRepository.GetById(id, MonitoredSeriesIncludes.Chapters, ct);
        if (series == null) throw new NotFoundException();

        if (string.IsNullOrEmpty(series.TitleOverride))
            throw new BadRequestException("Monitored series requires a title override to support metadata changes");

        var metadata = series.MetadataForDownloadRequest();
        var upstream = await metadataResolver.ResolveSeriesAsync(series.Provider, metadata, ct);
        if (upstream == null) throw new NotFoundException();

        var preferences = await unitOfWork.SettingsRepository.GetPreferencesAsync(ct);
        var request = new DownloadRequestDto
        {
            Provider = series.Provider,
            Id = series.ExternalId,
            BaseDir = series.BaseDir,
            TempTitle = series.TitleOverride,
            Metadata = metadata,
        };

        var updated = 0;
        var skipped = 0;
        var errors = new List<string>();

        var files = series.Chapters
            .Where(c => !string.IsNullOrEmpty(c.FilePath))
            .GroupBy(c => c.FilePath!, StringComparer.Ordinal);

        foreach (var file in files)
        {
            ct.ThrowIfCancellationRequested();

            try
            {
                file.Key.EnsureValidUserFilePath();
                var path = configuration.FullPath(file.Key);

                var chapters = file.ToList();
                Chapter? upstreamChapter = null;
                if (chapters.Count == 1)
                {
                    upstreamChapter = parserService.FindMatch(upstream.Chapters, chapters[0]);
                    if (upstreamChapter == null)
                    {
                        skipped++;
                        continue;
                    }
                }

                var ci = metadataService.CreateComicInfo(preferences, request, series.TitleOverride, upstream, upstreamChapter);
                if (ci == null)
                {
                    skipped++;
                    continue;
                }

                if (upstreamChapter == null)
                {
                    // Combined file, keep what identifies it
                    var existing = metadataService.ParseComicInfoFromFile(path);
                    ci.Volume = existing?.Volume ?? ci.Volume;
                    ci.Number = existing?.Number ?? ci.Number;
                }

                await metadataService.WriteComicInfo(ci, path, ct);
                updated++;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Failed to update metadata of {File}", file.Key);
                errors.Add($"{file.Key}: {ex.Message}");
            }
        }

        if (updated > 0)
            BackgroundJob.Enqueue(() => RefreshMetadata(series.Id, CancellationToken.None));

        return new UpdateFilesMetadataResultDto
        {
            Updated = updated,
            Skipped = skipped,
            Errors = errors,
        };
    }

    public async Task CombineChapters(Guid id, IReadOnlyCollection<Guid> chapterIds, CancellationToken ct = default)
    {
        var series = await unitOfWork.MonitoredSeriesRepository.GetById(id, MonitoredSeriesIncludes.Chapters, ct);
        if (series == null) throw new NotFoundException();

        var ids = chapterIds.Distinct().ToList();
        if (ids.Count < 2) throw new BadRequestException("Select at least two chapters");

        var chapters = series.Chapters.Where(c => ids.Contains(c.Id)).ToList();
        if (chapters.Count != ids.Count) throw new BadRequestException("One or more chapters were not found");

        var result = await chapterCombineService.Combine(series, chapters, ct);

        var replacedPaths = chapters.Select(c => c.FilePath).OfType<string>().Append(result.FilePath).ToList();

        foreach (var chapter in chapters)
        {
            chapter.FilePath = result.FilePath;
            chapter.ComicInfo = result.ComicInfo;
            // Made from several files, so it has no origin of its own
            chapter.AcquiredFileId = null;
        }

        await unitOfWork.CommitAsync(ct);
        await unitOfWork.AcquiredReleaseRepository.MarkSuperseded(replacedPaths, [], ct);
    }

    public async Task<List<RenameFileDto>> GetRenamePreview(Guid id, CancellationToken ct = default)
    {
        var series = await unitOfWork.MonitoredSeriesRepository.GetById(id, MonitoredSeriesIncludes.Chapters, ct);
        if (series == null) throw new NotFoundException();

        var preferences = await unitOfWork.SettingsRepository.GetPreferencesAsync(ct);

        return BuildRenamePlan(series, preferences);
    }

    public async Task<RenameFilesResultDto> RenameFiles(Guid id, IReadOnlyCollection<string> paths, CancellationToken ct = default)
    {
        var series = await unitOfWork.MonitoredSeriesRepository.GetById(id, MonitoredSeriesIncludes.Chapters, ct);
        if (series == null) throw new NotFoundException();

        var preferences = await unitOfWork.SettingsRepository.GetPreferencesAsync(ct);

        // Recompute server side, never trust client supplied destinations
        var selected = paths.ToHashSet(StringComparer.Ordinal);
        var plan = BuildRenamePlan(series, preferences)
            .Where(r => selected.Contains(r.CurrentPath))
            .ToList();

        var chaptersById = series.Chapters.ToDictionary(c => c.Id);
        var unMatchedByPath = (series.UnMatchedChapters ?? [])
            .GroupBy(f => f.Path, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);
        var errors = new List<string>();
        var renamed = 0;
        var renamedFiles = new List<RenameFileDto>();

        foreach (var rename in plan)
        {
            ct.ThrowIfCancellationRequested();

            try
            {
                rename.CurrentPath.EnsureValidUserFilePath();
                rename.NewPath.EnsureValidUserFilePath();

                var source = configuration.FullPath(rename.CurrentPath);
                var destination = configuration.FullPath(rename.NewPath);

                if (!fileSystem.File.Exists(source))
                {
                    errors.Add($"File not found: {rename.CurrentPath}");
                    continue;
                }

                var caseOnly = string.Equals(source, destination, StringComparison.OrdinalIgnoreCase);
                if (!caseOnly && fileSystem.File.Exists(destination))
                {
                    errors.Add($"File already exists: {rename.NewPath}");
                    continue;
                }

                if (caseOnly)
                {
                    // Case-insensitive file systems need an intermediate name to change casing
                    var temp = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
                    fileSystem.File.Move(source, temp);
                    fileSystem.File.Move(temp, destination);
                }
                else
                {
                    fileSystem.File.Move(source, destination);
                }

                foreach (var chapterId in rename.ChapterIds)
                {
                    if (chaptersById.TryGetValue(chapterId, out var chapter))
                        chapter.FilePath = rename.NewPath;
                }

                if (unMatchedByPath.TryGetValue(rename.CurrentPath, out var rawFiles))
                {
                    foreach (var rawFile in rawFiles)
                        rawFile.Path = rename.NewPath;
                }

                renamed++;
                renamedFiles.Add(rename);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or MnemaException)
            {
                logger.LogWarning(ex, "Failed to rename {Source} to {Destination}", rename.CurrentPath, rename.NewPath);
                errors.Add($"Failed to rename {rename.CurrentPath}: {ex.Message}");
            }
        }

        if (renamed > 0)
        {
            unitOfWork.MonitoredSeriesRepository.Update(series);
            await unitOfWork.CommitAsync(ct);

            foreach (var file in renamedFiles)
            {
                await unitOfWork.AcquiredReleaseRepository.UpdateImportedPath(file.CurrentPath, file.NewPath, ct);
            }

            await SendKavitaScanRequests(renamedFiles, ct);
        }

        logger.LogInformation("Renamed {Renamed}/{Total} files for {Title}", renamed, plan.Count, series.Title);

        return new RenameFilesResultDto
        {
            Renamed = renamed,
            Errors = errors,
        };
    }

    private async Task SendKavitaScanRequests(IEnumerable<RenameFileDto> renamed, CancellationToken ct)
    {
        try
        {
            var kavitaApiClient = await kavitaApiClientFactory.Create(ct);
            if (kavitaApiClient is null) return;

            if (!kavitaApiClient.Metadata.GetKey(KavitaConfigurationProvider.ScanAfterRename)) return;

            var mappings = kavitaApiClient.Metadata.GetKey(KavitaConfigurationProvider.PathMappings);

            var directories = renamed
                .Select(r => fileSystem.Path.GetDirectoryName(configuration.FullPath(r.NewPath)))
                .Where(dir => !string.IsNullOrEmpty(dir))
                .Select(dir => KavitaPathMapper.ToKavita(dir!, mappings))
                .Distinct(StringComparer.Ordinal)
                .ToList();

            foreach (var directory in directories)
            {
                if (directory.Contains(".."))
                {
                    logger.LogWarning("Skipping scan request for {Directory} as Kavita will reject the request", directory);
                    continue;
                }

                logger.LogDebug("Sending ScanFolder request for {Directory} after rename", directory);

                await kavitaApiClient.ScanFolderAsync(new ScanFolderDto
                {
                    ApiKey = kavitaApiClient.AuthenticationAuthKey,
                    FolderPath = directory,
                    AbortOnNoSeriesMatch = true,
                }, ct);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Failed to send Kavita scan request after renaming files");
        }
    }

    internal List<RenameFileDto> BuildRenamePlan(MonitoredSeries series, Preferences preferences)
    {
        var title = string.IsNullOrEmpty(series.TitleOverride) ? series.Title : series.TitleOverride;
        if (string.IsNullOrWhiteSpace(title)) throw new BadRequestException("Series has no title");

        var plan = new List<RenameFileDto>();
        // Names (without extension) already claimed per directory, used to keep one shots unique
        var claimedNames = new Dictionary<string, List<string>>(StringComparer.Ordinal);

        var matchedFiles = series.Chapters
            .Where(c => !string.IsNullOrEmpty(c.FilePath))
            .GroupBy(c => c.FilePath!, StringComparer.Ordinal)
            .OrderBy(g => g.Min(c => c.SortOrder))
            .Select(g =>
            {
                var chapters = g.ToList();
                return (CurrentPath: g.Key, Chapter: ChapterForFile(chapters), ChapterIds: chapters.Select(c => c.Id).ToList());
            });

        var matchedPaths = series.Chapters
            .Where(c => !string.IsNullOrEmpty(c.FilePath))
            .Select(c => c.FilePath!)
            .ToHashSet(StringComparer.Ordinal);

        // Files on disk without a matching (monitored) chapter, named from the markers parsed from the file
        var unMatchedFiles = (series.UnMatchedChapters ?? [])
            .Where(f => !string.IsNullOrEmpty(f.Path) && !matchedPaths.Contains(f.Path))
            .OrderBy(f => f.SortOrder)
            .Select(f => (CurrentPath: f.Path, Chapter: (Chapter?)ChapterForRawFile(f), ChapterIds: new List<Guid>()));

        foreach (var (currentPath, chapter, chapterIds) in matchedFiles.Concat(unMatchedFiles))
        {
            if (chapter == null)
            {
                logger.LogDebug("Not renaming {Path}, linked chapters span multiple volumes", currentPath);
                continue;
            }

            var directory = fileSystem.Path.GetDirectoryName(currentPath) ?? string.Empty;
            var extension = fileSystem.Path.GetExtension(currentPath);

            if (!claimedNames.TryGetValue(directory, out var claimed))
            {
                claimed = [];
                claimedNames[directory] = claimed;
            }

            var fileName = namingService.GetChapterFileName(preferences, title, chapter, series.ContentFormat, claimed);
            claimed.Add(fileName);

            var newPath = fileSystem.Path.Join(directory, fileName + extension);
            if (string.Equals(newPath, currentPath, StringComparison.Ordinal)) continue;

            plan.Add(new RenameFileDto
            {
                CurrentPath = currentPath,
                NewPath = newPath,
                ChapterIds = chapterIds,
            });
        }

        return plan;
    }

    private static Chapter ChapterForRawFile(RawFile file)
    {
        return new Chapter
        {
            Id = string.Empty,
            Title = file.ComicInfo?.Title ?? string.Empty,
            VolumeMarker = file.VolumeMarker,
            ChapterMarker = file.ChapterMarker,
        };
    }

    /// <summary>
    /// The chapter used for naming a file. A file backing multiple chapters (i.e. a combined volume) is named as a volume
    /// </summary>
    private static Chapter? ChapterForFile(List<MonitoredChapter> chapters)
    {
        if (chapters.Count == 1) return chapters[0].AsChapter();

        var volume = chapters[0].Volume;
        if (string.IsNullOrWhiteSpace(volume)) return null;
        if (chapters.Any(c => c.Volume.NormalizeVolumeMarker() != volume.NormalizeVolumeMarker())) return null;

        return new Chapter
        {
            Id = string.Empty,
            Title = string.Empty,
            VolumeMarker = volume,
            ChapterMarker = string.Empty,
        };
    }

    [AutomaticRetry(Attempts = 1)]
    public async Task StartDownload(Guid seriesId, bool firstDownload, CancellationToken ct = default)
    {
        var series = await unitOfWork.MonitoredSeriesRepository.GetById(seriesId, ct: ct);
        if (series == null) throw new NotFoundException();

        if (string.IsNullOrEmpty(series.ExternalId)) throw new BadRequestException("Series has no external id");

        var metadata = series.MetadataForDownloadRequest();
        metadata.SetKey(RequestConstants.FirstDownload, firstDownload);

        await downloadService.StartDownload(new DownloadRequestDto
        {
            Provider = series.Provider,
            Id = series.ExternalId,
            BaseDir = series.BaseDir,
            TempTitle = series.Title,
            Metadata = metadata,
            StartImmediately = true,
        });
    }

    public async Task BuyChapter(Guid seriesId, Guid chapterId, int price, CancellationToken ct = default)
    {
        var series = await unitOfWork.MonitoredSeriesRepository.GetById(seriesId, ct: ct);
        if (series == null) throw new NotFoundException();

        var chapter = await unitOfWork.MonitoredSeriesRepository.GetChapter(seriesId, chapterId, ct);
        if (chapter == null) throw new NotFoundException();

        if (chapter.Status != MonitoredChapterStatus.Locked)
            throw new BadRequestException("This chapter doesn't have to be bought");

        if (serviceProvider.GetKeyedService<IRepository>(series.Provider) is not IChapterStore store)
            throw new BadRequestException($"Buying chapters is not supported for {series.Provider}");

        var purchase = await store.BuyChapter(
            new ScheduledSeries(series.Id, series.Title, series.ExternalId, series.CoverUrl, series.Metadata),
            chapter.ExternalId, price, ct);

        if (purchase.State == ChapterPurchaseState.NotBought)
        {
            // Shows the new price if it changed
            backgroundJobClient.Enqueue<IMonitoredSeriesService>(s => s.RefreshMetadata(seriesId, CancellationToken.None));
            throw new BadRequestException(purchase.FailureReason);
        }

        backgroundJobClient.Enqueue<IMonitoredSeriesService>(s => s.DownloadBoughtChapter(seriesId, chapterId, CancellationToken.None));

        chapter.Status = MonitoredChapterStatus.Missing;
        chapter.Price = null;
        await unitOfWork.CommitAsync(CancellationToken.None);
    }

    public async Task DownloadBoughtChapter(Guid seriesId, Guid chapterId, CancellationToken ct = default)
    {
        var series = await unitOfWork.MonitoredSeriesRepository.GetById(seriesId, ct: ct);
        var chapter = await unitOfWork.MonitoredSeriesRepository.GetChapter(seriesId, chapterId, ct);
        if (series == null || chapter == null) return;

        if (chapter.Status is MonitoredChapterStatus.Available or MonitoredChapterStatus.NotMonitored) return;

        if (await downloadService.HasContent(series.Provider, series.ExternalId))
        {
            logger.LogDebug("{Title} is already being downloaded, waiting to download {Chapter}", series.Title, chapter.Title);
            backgroundJobClient.Schedule<IMonitoredSeriesService>(
                s => s.DownloadBoughtChapter(seriesId, chapterId, CancellationToken.None), TimeSpan.FromMinutes(1));
            return;
        }

        await StartDownload(seriesId, false, ct);
    }

    public async Task SearchForMissing(Guid seriesId, MetadataBag? metadata = null, CancellationToken ct = default)
    {
        var series = await unitOfWork.MonitoredSeriesRepository.GetById(seriesId, ct: ct);
        if (series == null) throw new NotFoundException();

        if (!CanSearchForMissing(series.Provider, series.ExternalId))
            throw new BadRequestException("Only series that download from Nyaa, without an external id, can be searched for");

        // Jobs are compared by their arguments, no options must always look the same
        metadata ??= [];

        if (JobStorage.Current.IsQueuedOrRunning<MonitoredSeriesScheduler>(s => s.DownloadMissing(seriesId, metadata, CancellationToken.None)))
        {
            logger.LogDebug("Already searching for {Title}, not starting another search", series.Title);
            return;
        }

        BackgroundJob.Enqueue<MonitoredSeriesScheduler>(s => s.DownloadMissing(seriesId, metadata, CancellationToken.None));
    }

    private static bool CanSearchForMissing(Provider provider, string? externalId)
    {
        return provider == Provider.Nyaa && string.IsNullOrEmpty(externalId);
    }

    public FormDefinition GetForm()
    {
        return new FormDefinition
        {
            Key = "series.edit-modal",
            Controls =
            [
                new TextFieldDefinition
                {
                    Key = "title",
                    Field = "title",
                    Validators = FormValidatorsBuilder.Required,
                },
                new TextFieldDefinition
                {
                    Key = RequestConstants.TitleOverride.Key,
                    Field = "titleOverride",
                },
                new MultiTextFieldDefinition
                {
                    Key = "valid-titles",
                    Field = "validTitles",
                    ForceSingle = true,
                },
                new DirectoryFieldDefinition
                {
                    Key = "base-dir",
                    Field = "baseDir",
                    Validators = FormValidatorsBuilder.Required,
                },
                FormFieldDefinitions.EnumDropDown("provider", "pipes.provider-name-pipe", IMonitoredSeriesService.SupportedProviders),
                FormFieldDefinitions.EnumDropDown<Format>("format", "pipes.format-pipe"),
                FormFieldDefinitions.EnumDropDown<ContentFormat>("contentFormat", "pipes.content-format-pipe"),
                new TextFieldDefinition
                {
                    Key = RequestConstants.HardcoverSeriesIdKey.Key,
                    Field = "hardcoverId",
                },
                new TextFieldDefinition
                {
                    Key = RequestConstants.MangaBakaKey.Key,
                    Field = "mangaBakaId",
                },
                new TextFieldDefinition
                {
                    Key = RequestConstants.ExternalIdKey.Key,
                    Field = "externalId",
                },
                new TextFieldDefinition
                {
                    Key = RequestConstants.DirectoryOverwrite.Key,
                    Advanced = true,
                },
                new SwitchFieldDefinition
                {
                    Key = RequestConstants.DisableScheduledDownloading.Key,
                    Advanced = true,
                }
            ]
        };
    }

    public async Task<FormDefinition> GetMetadataForm(Provider provider, CancellationToken ct = default)
    {
        var excludedKeys = GetForm().Controls.Select(c => c.Key).ToHashSet();

        var allControls = new List<FormFieldDefinition>();

        var repository = serviceProvider.GetKeyedService<IContentRepository>(provider);
        if (repository != null)
        {
            var controls = await repository.DownloadMetadata(ct);
            allControls.AddRange(controls.Where(c => !excludedKeys.Contains(c.Key)).ToList());
        }

        return new FormDefinition
        {
            Key = "series.provider-metadata",
            Controls = allControls
        };
    }

    [AutomaticRetry(Attempts = 1)]
    public async Task EnrichWithMetadata(Guid guid, CancellationToken ct = default)
    {
        var mSeries = await unitOfWork.MonitoredSeriesRepository.GetById(guid, MonitoredSeriesIncludes.Chapters, ct);
        if (mSeries == null) return;

        await using var activity = activityService.Start(ActivityCategory.Metadata, "Refreshing metadata", mSeries.Title);

        try
        {
            if (await RefreshMetadata(mSeries, false, ct))
            {
                activity.Success(mSeries.Title);
            }
            else
            {
                activity.Failed($"No usable metadata found for {mSeries.Title}");
            }
        }
        catch (Exception ex)
        {
            activity.Failed($"{mSeries.Title}: {ex.Message}");
            throw;
        }
    }

    public async Task RefreshMetadata(Guid guid, CancellationToken cancellationToken = default)
    {
        var mSeries = await unitOfWork.MonitoredSeriesRepository.GetById(guid, MonitoredSeriesIncludes.Chapters, cancellationToken);
        if (mSeries == null) return;

        await RefreshMetadata(mSeries, false, cancellationToken);
    }

    private async Task<bool> RefreshMetadata(MonitoredSeries mSeries, bool firstRun, CancellationToken ct)
    {
        var metadata = mSeries.MetadataForDownloadRequest();
        metadata.SetKey(MetadataResolverOptions.EnrichWithCovers, true);

        var resolveMetadata = metadata.Copy();
        resolveMetadata.SetKey(RequestConstants.IncludeLockedChapters, true);

        var series = await metadataResolver.ResolveSeriesAsync(mSeries.Provider, resolveMetadata, ct);
        if (series == null)
        {
            logger.LogWarning("Monitored series {Title} has no metadata linked. Nothing will be downloaded", mSeries.Title);
            return false;
        }

        if (firstRun)
        {
            var pref = await unitOfWork.SettingsRepository.GetPreferencesAsync(ct);

            if (pref.PinSubscriptionTitles && string.IsNullOrEmpty(mSeries.TitleOverride) && !string.IsNullOrEmpty(series.Title))
            {
                mSeries.TitleOverride = series.Title;
                unitOfWork.MonitoredSeriesRepository.Update(mSeries);
                await unitOfWork.CommitAsync(ct);

                metadata = mSeries.MetadataForDownloadRequest();
            }
        }

        var title = metadata.GetKey(RequestConstants.TitleOverride) ?? series.Title;
        if (string.IsNullOrEmpty(title))
        {
            logger.LogWarning("Resolved series {Title} has no title. not using as metadata", mSeries.Title);
            return false;
        }

        if (!string.IsNullOrEmpty(series.CoverUrl))
        {
            mSeries.CoverUrl = series.CoverUrl.StartsWith("proxy") ? $"api/{series.CoverUrl}" : series.CoverUrl;
        }

        mSeries.BackgroundUrl = series.BackgroundUrl;
        mSeries.RefUrl = series.RefUrl;
        mSeries.Summary = series.Summary;
        mSeries.PublicationStatus = series.Status;

        // Must happen before scanning, the scanner parses files using the series' (content) format
        ApplyUpstreamContentFormat(mSeries, series.ContentFormat);

        var path = Path.Join(mSeries.BaseDir, mSeries.DirectoryName(title));
        var onDiskContent = scannerService.ScanDirectory(path, mSeries.ContentFormat, mSeries.Format, ct);

        SyncChapters(mSeries, series.Chapters, onDiskContent);
        await LinkAcquiredFiles(mSeries, ct);

        mSeries.LastDataRefreshUtc = DateTime.UtcNow;

        await unitOfWork.CommitAsync(ct);

        await messageService.MetadataRefreshed(mSeries.Id);

        return true;
    }

    private static void ApplyUpstreamContentFormat(MonitoredSeries mSeries, ContentFormat? upstreamContentFormat)
    {
        if (upstreamContentFormat == null)
            return;

        mSeries.ContentFormat = upstreamContentFormat.Value;
        mSeries.Format = upstreamContentFormat switch
        {
            ContentFormat.Comic or ContentFormat.Manga => Format.Archive,
            ContentFormat.LightNovel or ContentFormat.Book => Format.Epub,
            _ => mSeries.Format
        };
    }

    private async Task LinkAcquiredFiles(MonitoredSeries mSeries, CancellationToken ct)
    {
        var paths = mSeries.Chapters.Select(c => c.FilePath).OfType<string>().Distinct().ToList();
        var fileIds = await unitOfWork.AcquiredReleaseRepository.GetImportedFileIds(paths, ct);

        foreach (var chapter in mSeries.Chapters)
        {
            chapter.AcquiredFileId = chapter.FilePath != null && fileIds.TryGetValue(chapter.FilePath, out var fileId)
                ? fileId
                : null;
        }
    }

    internal void SyncChapters(MonitoredSeries mSeries, IList<Chapter> upstreamChapters, List<OnDiskContent> onDiskContent)
    {
        var existingChapters = mSeries.Chapters;
        mSeries.Chapters = [];

        var upstreamIds = upstreamChapters.Select(c => c.Id).ToHashSet();
        var removedChapters = existingChapters.Where(c => !upstreamIds.Contains(c.ExternalId));
        unitOfWork.MonitoredSeriesRepository.RemoveRange(removedChapters);

        // The only volume may not have a volume in its file name
        if (upstreamChapters.Count == 1 && onDiskContent.Count == 1
            && parserService.FindMatch(upstreamChapters, onDiskContent[0]) is { } onlyVolume)
        {
            onDiskContent[0].Volume = onlyVolume.VolumeMarker;
        }

        var matchedFiles = new HashSet<OnDiskContent>();

        foreach (var upstreamChapter in upstreamChapters)
        {
            var existingChapter = existingChapters.FirstOrDefault(c => c.ExternalId == upstreamChapter.Id);
            mSeries.Chapters.Add(SyncChapter(existingChapter, upstreamChapter, onDiskContent, matchedFiles));
        }

        var unMatchedFiles = onDiskContent.Where(file => !matchedFiles.Contains(file)).Select(file => new RawFile
        {
            Path = configuration.UserPath(file.Path),
            Chapter = file.ChapterMarker,
            Volume = file.VolumeMarker,
            ComicInfo = file.ComicInfo
        });

        mSeries.UnMatchedChapters.Clear();
        mSeries.UnMatchedChapters.AddRange(parserService.Sort(unMatchedFiles).Select((file, idx) => file with
        {
            SortOrder = idx,
        }));
    }

    private MonitoredChapter SyncChapter(MonitoredChapter? existingChapter, Chapter upstreamChapter,
        List<OnDiskContent> onDiskContent, HashSet<OnDiskContent> matchedFiles)
    {
        var matchingFile = parserService.FindMatch(onDiskContent, upstreamChapter);
        if (matchingFile != null)
        {
            matchedFiles.Add(matchingFile);
        }

        if (existingChapter?.Status == MonitoredChapterStatus.NotMonitored)
        {
            PatchChapterMetadata(existingChapter, upstreamChapter);
            return existingChapter;
        }

        var mChapter = existingChapter ?? new MonitoredChapter();
        PatchChapterMetadata(mChapter, upstreamChapter);
        mChapter.FilePath = matchingFile?.Path is null ? null : configuration.UserPath(matchingFile.Path);
        mChapter.ComicInfo = matchingFile?.ComicInfo;
        mChapter.Status = DetermineStatus(matchingFile, upstreamChapter);

        return mChapter;
    }

    private static MonitoredChapterStatus DetermineStatus(OnDiskContent? matchingFile, Chapter upstreamChapter)
    {
        if (matchingFile != null)
            return MonitoredChapterStatus.Available;

        if (upstreamChapter.IsLocked)
            return MonitoredChapterStatus.Locked;

        if (upstreamChapter.ReleaseDate?.Date > DateTime.UtcNow.Date)
            return MonitoredChapterStatus.Upcoming;

        return MonitoredChapterStatus.Missing;
    }

    private void PatchChapterMetadata(MonitoredChapter? mChapter, Chapter chapter)
    {
        if (mChapter == null)
            return;

        mChapter.ExternalId = chapter.Id;
        mChapter.Title = chapter.Title;
        mChapter.Summary = chapter.Summary;
        mChapter.Volume = parserService.EmptyIfLooseLeafVolume(chapter.VolumeMarker);
        mChapter.Chapter = parserService.EmptyIfDefaultChapter(chapter.ChapterMarker);
        mChapter.CoverUrl = chapter.CoverUrl;
        mChapter.RefUrl = chapter.RefUrl;
        mChapter.ReleaseDate = chapter.ReleaseDate?.ToUniversalTime();
        mChapter.Price = chapter.Price;
        mChapter.SortOrder = chapter.SortOrder ?? ParserService.SpecialVolumeNumber;
    }


}
