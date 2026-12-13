using Mnema.Common.Helpers;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO.Abstractions;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AutoMapper;
using Hangfire;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OutputCaching;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Mnema.API.Connections;
using Mnema.API.Content.Covers;
using Mnema.API.Content.Downloads;
using Mnema.API.Content.Parsing;
using Mnema.API.Content.Providers;
using Mnema.API.Data;
using Mnema.API.Metadata;
using Mnema.API.Monitoring;
using Mnema.API.Notifications;
using Mnema.API.Scheduling;
using Mnema.API.Search;
using Mnema.API.Settings;
using Mnema.Common;
using Mnema.Common.Extensions;
using Mnema.Models.DTOs.Content;
using Mnema.Models.DTOs.UI;
using Mnema.Models.Entities.Content;
using Mnema.Models.Enums;
using Mnema.Models.Internal;
using Mnema.Models.Publication;
using Mnema.Providers.Managers.Dropped;
using Mnema.Server.Configuration;

namespace Mnema.Server.Controllers;

[Authorize(Roles.Subscriptions)]
public class MonitoredSeriesController(
    ILogger<MonitoredSeriesController> logger,
    IUnitOfWork unitOfWork,
    IMonitoredSeriesService monitoredSeriesService,
    IMetadataResolver metadataResolver,
    IMessageService messageService,
    ISearchService searchService,
    IDownloadService downloadService,
    IConnectionService connectionService,
    IParserService parserService,
    IMetadataService metadataService,
    IFileSystem fileSystem,
    ISettingsService settingsService,
    [FromKeyedServices(ICleanupService.RawFileCleanupServiceKey)] ICleanupService cleanupService,
    ICoverService coverService,
    IMapper mapper,
    ApplicationConfiguration configuration,
    IHostApplicationLifetime applicationLifetime
) : BaseApiController
{

    private const long MaxFileSizeInBytes = 512 * 1024 * 1024; // 512 MB

    private static readonly FileExtensionContentTypeProvider FileTypeProvider = new();

    [HttpPost("all")]
    public async Task<ActionResult<PagedList<MonitoredSeriesDto>>> GetAll(
        [FromBody] MonitoredSeriesSearchQueryDto searchQueryDto,
        [FromQuery] PaginationParams? paginationParams = null)
    {
        paginationParams ??= PaginationParams.Default;

        return Ok(await unitOfWork.MonitoredSeriesRepository.GetMonitoredSeriesDtosForUser(searchQueryDto, paginationParams, HttpContext.RequestAborted));
    }

    [HttpGet("lookup")]
    public async Task<ActionResult<List<MonitoredSeriesLookupDto>>> Lookup([FromQuery] string query = "",
        [FromQuery] int limit = 5)
    {
        return Ok(await unitOfWork.MonitoredSeriesRepository.LookupMonitoredSeries(query, limit,
            HttpContext.RequestAborted));
    }

    [HttpGet("any")]
    public async Task<ActionResult<bool>> HasMonitoredSeries()
    {
        return Ok(await unitOfWork.MonitoredSeriesRepository.AnyAsync(HttpContext.RequestAborted));
    }

    [HttpGet("any-without-external-id")]
    public async Task<ActionResult<bool>> AnyWithoutExternalId()
    {
        return Ok(await unitOfWork.MonitoredSeriesRepository.AnyWithoutExternalIdAsync(HttpContext.RequestAborted));
    }

    [HttpGet("providers")]
    public async Task<ActionResult<List<Provider>>> InUseProviders()
    {
        return Ok(await unitOfWork.MonitoredSeriesRepository.GetProviders(HttpContext.RequestAborted));
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<MonitoredSeriesDto>> Get(Guid id)
    {
        var series = await unitOfWork.MonitoredSeriesRepository.GetDtoById(id, MonitoredSeriesIncludes.Chapters, HttpContext.RequestAborted);
        if (series == null) return NotFound();

        return Ok(series);
    }

    [HttpPost("update")]
    public async Task<ActionResult<Guid>> Update([FromBody] CreateOrUpdateMonitoredSeriesDto updateDto)
    {
        await monitoredSeriesService.UpdateMonitoredSeries(updateDto, HttpContext.RequestAborted);

        return Ok(updateDto.Id);
    }

    [HttpPost("new")]
    public async Task<ActionResult<Guid>> Create([FromBody] CreateOrUpdateMonitoredSeriesDto createDto)
    {
        var newId = await monitoredSeriesService.CreateMonitoredSeries(createDto, HttpContext.RequestAborted);

        return Ok(newId);
    }

    [HttpGet("{id:guid}/resolved-series")]
    public async Task<ActionResult<Series>> GetResolvedSeries(Guid id)
    {
        var monitoredSeries = await unitOfWork.MonitoredSeriesRepository.GetById(id, MonitoredSeriesIncludes.Chapters, HttpContext.RequestAborted);
        if (monitoredSeries == null) return NotFound();

        var series = await metadataResolver.ResolveSeriesAsync(monitoredSeries.Provider, monitoredSeries.MetadataForDownloadRequest(), HttpContext.RequestAborted);

        return Ok(series);
    }

    [HttpPost("{id:guid}/refresh-metadata")]
    public async Task<IActionResult> RefreshMetadata(Guid id)
    {
        var monitoredSeries = await unitOfWork.MonitoredSeriesRepository.GetById(id, MonitoredSeriesIncludes.Chapters, HttpContext.RequestAborted);
        if (monitoredSeries == null) return NotFound();

        BackgroundJob.Enqueue(() => monitoredSeriesService.EnrichWithMetadata(id, cancellationToken: CancellationToken.None));

        return Ok();
    }

    [HttpGet("{id:guid}/search")]
    public async Task<ActionResult<PagedList<SearchResult>>> Search(Guid id, [FromQuery] PaginationParams paginationParams)
    {
        var mSeries = await unitOfWork.MonitoredSeriesRepository.GetById(id, MonitoredSeriesIncludes.Chapters, HttpContext.RequestAborted);
        if (mSeries == null) return NotFound();

        var req = new SearchRequest
        {
            Provider = mSeries.Provider,
            Query = mSeries.Metadata.GetKey(RequestConstants.TitleOverride) ?? mSeries.Title,
            Modifiers = mSeries.MetadataForDownloadRequest()
        };

        return Ok(await searchService.Search(req, paginationParams, HttpContext.RequestAborted));
    }

    [HttpPost("{id:guid}/download")]
    public async Task<IActionResult> Download(Guid id, SearchResult result)
    {
        var mSeries = await unitOfWork.MonitoredSeriesRepository.GetById(id, MonitoredSeriesIncludes.Chapters, HttpContext.RequestAborted);
        if (mSeries == null) return NotFound();

        if (mSeries.Provider != result.Provider) return BadRequest();

        var req = new DownloadRequestDto
        {
            Provider = result.Provider,
            Id = result.Id,
            BaseDir = mSeries.BaseDir,
            TempTitle = mSeries.Title,
            Metadata = mSeries.MetadataForDownloadRequest(),
            DownloadUrl = result.DownloadUrl,
            StartImmediately = true
        };

        await downloadService.StartDownload(req);

        return Ok();
    }

    [HttpPost("{id:guid}/download-external-id")]
    public async Task<IActionResult> DownloadExternalId(Guid id)
    {
        var mSeries = await unitOfWork.MonitoredSeriesRepository.GetById(id, MonitoredSeriesIncludes.Chapters, HttpContext.RequestAborted);
        if (mSeries == null) return NotFound();

        if (string.IsNullOrWhiteSpace(mSeries.ExternalId)) return BadRequest();

        await monitoredSeriesService.StartDownload(id, false, HttpContext.RequestAborted);

        return Ok();
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id)
    {
        var series = await unitOfWork.MonitoredSeriesRepository.GetById(id, MonitoredSeriesIncludes.Chapters, HttpContext.RequestAborted);
        if (series == null) return NotFound();

        unitOfWork.MonitoredSeriesRepository.Remove(series);

        await unitOfWork.CommitAsync();

        await connectionService.CommunicateSeriesUnmonitored(series.Id);

        return Ok();
    }

    [HttpPost("{id:guid}/{chapterId:guid}/set-status")]
    public async Task<IActionResult> SetChapterStatus(Guid id, Guid chapterId, [FromQuery] MonitoredChapterStatus status)
    {
        var series = await unitOfWork.MonitoredSeriesRepository.GetById(id, MonitoredSeriesIncludes.Chapters, HttpContext.RequestAborted);
        if (series == null) return NotFound();

        var chapter = series.Chapters.FirstOrDefault(c => c.Id == chapterId);
        if (chapter == null) return NotFound();

        chapter.Status = status;

        await unitOfWork.CommitAsync();

        return Ok();
    }

    [HttpGet("{id:guid}/covers")]
    public async Task<ActionResult<List<CoverDto>>> GetCovers(Guid id)
    {
        var series = await unitOfWork.MonitoredSeriesRepository.GetById(id, MonitoredSeriesIncludes.Chapters, HttpContext.RequestAborted);
        if (series == null) return NotFound();

        var covers = await coverService.GetCovers(series, HttpContext.RequestAborted);

        return Ok(mapper.Map<List<CoverDto>>(covers));
    }

    [HttpGet("{id:guid}/{chapterId:guid}/cover")]
    [OutputCache(PolicyName = CacheProfiles.OneWeek, VaryByRouteValueNames = ["id", "chapterId"], VaryByQueryKeys = ["v"])]
    public async Task<IActionResult> GetCover(Guid id, Guid chapterId)
    {
        var series = await unitOfWork.MonitoredSeriesRepository.GetById(id, MonitoredSeriesIncludes.Chapters, HttpContext.RequestAborted);
        if (series == null) return NotFound();

        var chapter = series.Chapters.FirstOrDefault(c => c.Id == chapterId);
        if (chapter == null) return NotFound();

        var cover = await coverService.GetArchiveCover(chapter, HttpContext.RequestAborted);
        if (cover == null) return NotFound();

        FileTypeProvider.TryGetContentType(cover.Extension, out var contentType);

        return File(cover.Data, contentType ?? "image/jpeg");
    }

    [HttpPost("{id:guid}/covers")]
    public async Task<IActionResult> UpdateCovers(Guid id, [FromBody] UpdateCoversDto updateCoversDto)
    {
        var series = await unitOfWork.MonitoredSeriesRepository.GetById(id, MonitoredSeriesIncludes.Chapters, HttpContext.RequestAborted);
        if (series == null) return NotFound();

        var chapterIds = updateCoversDto.ChapterIds.Distinct().ToHashSet();
        var chapters = series.Chapters.Where(c => chapterIds.Contains(c.Id)).ToList();
        if (chapters.Count != chapterIds.Count) return BadRequest("One or more chapters were not found");

        await coverService.UpdateCovers(series, chapters, updateCoversDto.CoverUrl, HttpContext.RequestAborted);

        return Ok();
    }

    [HttpPost("{id:guid}/combine")]
    public async Task<IActionResult> Combine(Guid id, [FromBody] CombineChaptersDto combineDto)
    {
        if (combineDto?.ChapterIds is null) return BadRequest();

        await monitoredSeriesService.CombineChapters(id, combineDto.ChapterIds, HttpContext.RequestAborted);

        return Ok();
    }

    [HttpGet("{id:guid}/rename")]
    public async Task<ActionResult<List<RenameFileDto>>> GetRenamePreview(Guid id)
    {
        return Ok(await monitoredSeriesService.GetRenamePreview(id, HttpContext.RequestAborted));
    }

    [HttpPost("{id:guid}/rename")]
    public async Task<ActionResult<RenameFilesResultDto>> RenameFiles(Guid id, [FromBody] RenameFilesDto renameDto)
    {
        if (renameDto?.Paths is null || renameDto.Paths.Count == 0) return BadRequest();

        // Not using the request token, a half finished rename should still be persisted
        return Ok(await monitoredSeriesService.RenameFiles(id, renameDto.Paths, applicationLifetime.ApplicationStopping));
    }

    [HttpGet("missing-chapters")]
    public async Task<ActionResult<PagedList<MonitoredChapterDto>>> GetMissingChapters(
        [FromQuery] PaginationParams pagination)
    {
        return Ok(await unitOfWork.MonitoredSeriesRepository.GetMissingChapters(pagination, HttpContext.RequestAborted));
    }

    [HttpGet("{id:guid}/file-info")]
    public async Task<ActionResult<FileInfoDto?>> GetFileInfo(Guid id, [FromQuery] string filePath)
    {
        if (string.IsNullOrEmpty(filePath)) return BadRequest();

        var series = await unitOfWork.MonitoredSeriesRepository.GetById(id, MonitoredSeriesIncludes.Chapters, HttpContext.RequestAborted);
        if (series == null) return NotFound();

        var chapter = series.Chapters.FirstOrDefault(c => c.FilePath == filePath);
        if (chapter != null)
        {
            return Ok(new FileInfoDto
            {
                Path = chapter.FilePath!,
                Volume = chapter.Volume,
                Chapter = chapter.Chapter,
                Metadata = FileMetadataDto.FromComicInfo(chapter.ComicInfo)
            });
        }

        var unMatchedChapter = series.UnMatchedChapters.FirstOrDefault(c => c.Path == filePath);
        if (unMatchedChapter != null)
        {
            return Ok(new FileInfoDto
            {
                Path = unMatchedChapter.Path,
                Volume = unMatchedChapter.VolumeMarker,
                Chapter = unMatchedChapter.ChapterMarker,
                Metadata = FileMetadataDto.FromComicInfo(unMatchedChapter.ComicInfo)
            });
        }

        return NotFound();
    }

    [HttpGet("{id:guid}/{chapterId:guid}/metadata")]
    [OutputCache(PolicyName = CacheProfiles.FiveMinutes)]
    public async Task<ActionResult<FileMetadataDto>> GetFileMetadata(Guid id, Guid chapterId)
    {
        var series = await unitOfWork.MonitoredSeriesRepository.GetById(id, MonitoredSeriesIncludes.Chapters, HttpContext.RequestAborted);
        if (series == null) return NotFound();

        if (string.IsNullOrEmpty(series.TitleOverride))
            return BadRequest("Monitored series requires a title override to support metadata changes");

        MonitoredChapter? chapter = null;
        if (chapterId != Guid.Empty)
        {
            chapter = series.Chapters.FirstOrDefault(c => c.Id == chapterId);
            if (chapter == null) return BadRequest("Chapter not found");
        }

        var metadata = series.MetadataForDownloadRequest();
        var resolvedSeries = await metadataResolver.ResolveSeriesAsync(series.Provider, metadata, HttpContext.RequestAborted);
        if (resolvedSeries == null) return NotFound();

        Chapter? resolvedChapter = null;
        if (chapter is not null)
        {
            resolvedChapter = parserService.FindMatch(resolvedSeries.Chapters, chapter);
            if (resolvedChapter == null) return NotFound();
        }

        var preferences = await unitOfWork.SettingsRepository.GetPreferencesAsync(HttpContext.RequestAborted);

        var ci = metadataService.CreateComicInfo(preferences, new DownloadRequestDto
        {
            Provider = series.Provider,
            Id = series.ExternalId,
            BaseDir = series.BaseDir,
            TempTitle = series.TitleOverride,
            Metadata = metadata
        }, series.TitleOverride, resolvedSeries, resolvedChapter);

        return Ok(FileMetadataDto.FromComicInfo(ci));
    }

    [HttpPost("{id:guid}/file-metadata")]
    public async Task<IActionResult> WriteFileMetadata(Guid id, [FromQuery] string filePath, [FromBody] FileMetadataDto metadata)
    {
        if (string.IsNullOrEmpty(filePath)) return BadRequest();

        await monitoredSeriesService.UpdateFileMetadata(id, filePath, metadata, HttpContext.RequestAborted);

        return Ok();
    }

    [HttpPost("{id:guid}/file-metadata/update-all")]
    public async Task<ActionResult<UpdateFilesMetadataResultDto>> UpdateAllFileMetadata(Guid id)
    {
        // Not using the request token, a half finished update should still be persisted
        return Ok(await monitoredSeriesService.UpdateAllFileMetadata(id, applicationLifetime.ApplicationStopping));
    }

    [HttpGet("form")]
    public ActionResult<FormDefinition> GetForm()
    {
        return Ok(monitoredSeriesService.GetForm());
    }

    [HttpGet("metadata-form")]
    public async Task<ActionResult<FormDefinition>> GetMetadataForm([FromQuery] Provider provider)
    {
        return Ok(await monitoredSeriesService.GetMetadataForm(provider, HttpContext.RequestAborted));
    }

    [HttpPost("{id:guid}/upload")]
    [RequestSizeLimit(MaxFileSizeInBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxFileSizeInBytes)]
    public async Task<IActionResult> Upload(Guid id, List<IFormFile> files, CancellationToken ct)
    {
        if (files.Count <= 0) return BadRequest();

        if (await unitOfWork.DroppedContentRepository.ExistsByMonitoredSeriesIdAsync(id, ct))
        {
            return BadRequest("A dropped content import for this monitored series is already running. Please wait");
        }

        var monitoredSeries = await unitOfWork.MonitoredSeriesRepository.GetById(id, ct: ct);
        if (monitoredSeries is null) return NotFound();

        var metadata = new MetadataBag();
        foreach (var (key, values) in monitoredSeries.MetadataForDownloadRequest())
        {
            metadata[key] = values.ToList();
        }

        var droppedContent = new DroppedContent
        {
            MonitoredSeriesId = id,
            Title = monitoredSeries.Title,
            Summary = monitoredSeries.Summary,
            BaseDir = monitoredSeries.BaseDir,
            CoverUrl = monitoredSeries.CoverUrl,
            Metadata = metadata,
            Files = await SaveDroppedFiles(id.ToString(), files, monitoredSeries.ContentFormat, ct),
        };

        await StartDroppedContent(droppedContent, ct);

        return Ok();
    }

    [HttpPost("upload")]
    [RequestSizeLimit(MaxFileSizeInBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxFileSizeInBytes)]
    public async Task<IActionResult> UploadForExternalId([FromForm] MetadataProvider provider,
        [FromForm] string externalId, [FromForm] string baseDir, List<IFormFile> files, CancellationToken ct)
    {
        if (files.Count <= 0 || string.IsNullOrWhiteSpace(externalId) || string.IsNullOrEmpty(baseDir)) return BadRequest();
        if (PathHelper.ContainsTraversal(baseDir)) return BadRequest("Invalid base directory");

        var metadata = new MetadataBag();
        switch (provider)
        {
            case Mnema.Models.Enums.MetadataProvider.Hardcover:
                metadata.SetKey(RequestConstants.HardcoverSeriesIdKey, externalId);
                break;
            case Mnema.Models.Enums.MetadataProvider.Mangabaka:
                metadata.SetKey(RequestConstants.MangaBakaKey, externalId);
                break;
            default:
                return BadRequest("Unsupported metadata provider");
        }

        var series = await metadataResolver.ResolveSeriesAsync(Provider.GenericFile, metadata, ct);
        if (series is null) return NotFound();

        var contentFormat = series.ContentFormat ?? files
            .Select(f => fileSystem.Path.GetExtension(f.FileName).ContentFormatFromFileExt())
            .FirstOrDefault(f => f != null) ?? ContentFormat.Manga;

        var format = contentFormat is ContentFormat.Manga or ContentFormat.Comic ? Format.Archive : Format.Epub;

        metadata.SetKey(RequestConstants.FormatKey, format);
        metadata.SetKey(RequestConstants.ContentFormatKey, contentFormat);
        metadata.SetKey(RequestConstants.TitleOverride, series.Title);

        var droppedContent = new DroppedContent
        {
            Id = Guid.NewGuid(),
            Title = series.Title,
            Summary = series.Summary,
            BaseDir = PathHelper.Normalize(baseDir.Trim()),
            CoverUrl = series.CoverUrl,
            Metadata = metadata,
        };

        droppedContent.Files = await SaveDroppedFiles(droppedContent.Id.ToString(), files, contentFormat, ct);

        await StartDroppedContent(droppedContent, ct);

        return Ok();
    }

    private async Task<List<DownloadFile>> SaveDroppedFiles(string directoryName, List<IFormFile> files,
        ContentFormat contentFormat, CancellationToken ct)
    {
        var downloadDir = await settingsService.GetSettingAsync(ServerSettingKeys.DownloadDir, ct);
        var downloadDirectory = fileSystem.Path.Join(downloadDir, directoryName);
        if (!fileSystem.Directory.Exists(downloadDirectory))
        {
            fileSystem.Directory.CreateDirectory(downloadDirectory);
        }

        List<DownloadFile> downloadFiles = [];
        foreach (var file in files)
        {
            if (file.Length == 0) continue;

            var safeFileName = fileSystem.Path.GetFileName(file.FileName);
            var destinationPath = fileSystem.Path.Combine(downloadDirectory, safeFileName);

            await using (var targetStream = fileSystem.File.Create(destinationPath))
            {
                await file.CopyToAsync(targetStream, ct);
            }

            var parseResult = parserService.FullParse(safeFileName, contentFormat);

            downloadFiles.Add(new DownloadFile
            {
                FileName = safeFileName,
                FullPath = safeFileName,
                FileSize = fileSystem.FileInfo.New(destinationPath).Length,
                VolumeMarker = parseResult.VolumeMarker,
                ChapterMarker = parseResult.ChapterMarker,
                Selected = true,
            });
        }

        return downloadFiles;
    }

    private async Task StartDroppedContent(DroppedContent droppedContent, CancellationToken ct)
    {
        unitOfWork.DroppedContentRepository.Add(droppedContent);
        await unitOfWork.CommitAsync(ct);

        await messageService.AddContent(new DroppedContentAdaptor(droppedContent).DownloadInfo);

        BackgroundJob.Enqueue(() => Cleanup(droppedContent.Id, CancellationToken.None));
    }

    [AutomaticRetry(Attempts = 0)]
    [Queue(HangfireQueue.TorrentCleanup)]
    [DisableConcurrentExecution(timeoutInSeconds: 86400 * 2)]
    public async Task Cleanup(Guid id, CancellationToken ct)
    {
        var droppedContent = await unitOfWork.DroppedContentRepository.GetById(id, ct);
        if (droppedContent is null) return;

        var downloadDir = await settingsService.GetSettingAsync(ServerSettingKeys.DownloadDir, ct);

        var adaptor = new DroppedContentAdaptor(droppedContent);

        var sw = Stopwatch.StartNew();

        await cleanupService.CleanupAsync(adaptor, ct);

        var downloadDirectory = fileSystem.Path.Join(downloadDir, adaptor.DownloadDir);
        if (fileSystem.Directory.Exists(downloadDirectory))
        {
            fileSystem.Directory.Delete(downloadDirectory, true);
        }

        await unitOfWork.DroppedContentRepository.DeleteById(id, ct);

        logger.LogInformation("Imported {FileCount} for {SeriesName} in {Time}",
            droppedContent.Files.Count, adaptor.Title, sw.Elapsed.ToReadableString());

        await messageService.DeleteContent(adaptor.Id);
        connectionService.CommunicateDownloadFinished(adaptor.DownloadInfo);

        if (droppedContent.MonitoredSeriesId is { } monitoredSeriesId)
        {
            BackgroundJob.Enqueue<IMonitoredSeriesService>(s
                => s.EnrichWithMetadata(monitoredSeriesId, CancellationToken.None));
        }
    }

}
