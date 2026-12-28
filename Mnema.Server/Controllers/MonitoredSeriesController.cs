using System;
using System.Collections.Generic;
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
using Mnema.API.Content.Releases;
using Mnema.API.Data;
using Mnema.API.Metadata;
using Mnema.API.Monitoring;
using Mnema.API.Scheduling;
using Mnema.API.Search;
using Mnema.Common;
using Mnema.Common.Exceptions;
using Mnema.Common.Extensions;
using Mnema.Models.DTOs.Content;
using Mnema.Models.Entities.Content;
using Mnema.Models.Enums;
using Mnema.Models.Internal;
using Mnema.Models.Publication;
using Mnema.Server.Configuration;

namespace Mnema.Server.Controllers;

[Authorize(Roles.Subscriptions)]
public class MonitoredSeriesController(
    IUnitOfWork unitOfWork,
    IMonitoredSeriesService monitoredSeriesService,
    IMetadataResolver metadataResolver,
    ISearchService searchService,
    IDownloadService downloadService,
    IConnectionService connectionService,
    IParserService parserService,
    IMetadataService metadataService,
    IUploadService uploadService,
    ICoverService coverService,
    IMapper mapper,
    ApplicationConfiguration configuration,
    IHostApplicationLifetime applicationLifetime
) : BaseApiController
{

    private const long MaxFileSizeInBytes = 512 * 1024 * 1024; // 512 MB

    private static readonly FileExtensionContentTypeProvider FileTypeProvider = new();

    [HttpPost("all")]
    public async Task<ActionResult<PagedList<MonitoredSeriesListItemDto>>> GetAll(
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
        var monitoredSeries = await unitOfWork.MonitoredSeriesRepository.GetById(id, ct: HttpContext.RequestAborted);
        if (monitoredSeries == null) return NotFound();

        var series = await metadataResolver.ResolveSeriesAsync(monitoredSeries.Provider, monitoredSeries.MetadataForDownloadRequest(), HttpContext.RequestAborted);

        return Ok(series);
    }

    [HttpPost("{id:guid}/refresh-metadata")]
    public async Task<IActionResult> RefreshMetadata(Guid id)
    {
        if (!await unitOfWork.MonitoredSeriesRepository.Exists(id, HttpContext.RequestAborted)) return NotFound();

        BackgroundJob.Enqueue(() => monitoredSeriesService.EnrichWithMetadata(id, cancellationToken: CancellationToken.None));

        return Ok();
    }

    [HttpGet("{id:guid}/search")]
    public async Task<ActionResult<PagedList<SearchResult>>> Search(Guid id, [FromQuery] PaginationParams paginationParams)
    {
        var mSeries = await unitOfWork.MonitoredSeriesRepository.GetById(id, ct: HttpContext.RequestAborted);
        if (mSeries == null) return NotFound();

        var req = new SearchRequest
        {
            Provider = mSeries.Provider,
            Query = mSeries.TitleOverride.OrNonEmpty(mSeries.Title),
            Modifiers = mSeries.MetadataForDownloadRequest()
        };

        return Ok(await searchService.Search(req, paginationParams, HttpContext.RequestAborted));
    }

    [HttpPost("{id:guid}/download")]
    public async Task<IActionResult> Download(Guid id, SearchResult result)
    {
        var mSeries = await unitOfWork.MonitoredSeriesRepository.GetById(id, ct: HttpContext.RequestAborted);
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
            ReleaseName = result.Name,
            StartImmediately = true
        };

        await downloadService.StartDownload(req);

        return Ok();
    }

    [HttpPost("{id:guid}/download-external-id")]
    public async Task<IActionResult> DownloadExternalId(Guid id)
    {
        var mSeries = await unitOfWork.MonitoredSeriesRepository.GetById(id, ct: HttpContext.RequestAborted);
        if (mSeries == null) return NotFound();

        if (string.IsNullOrWhiteSpace(mSeries.ExternalId)) return BadRequest();

        await monitoredSeriesService.StartDownload(id, false, HttpContext.RequestAborted);

        return Ok();
    }

    [HttpPost("{id:guid}/auto-search")]
    public async Task<IActionResult> AutoSearch(Guid id, [FromBody] MetadataBag metadata)
    {
        await monitoredSeriesService.SearchForMissing(id, metadata, HttpContext.RequestAborted);

        return Ok();
    }

    [HttpPost("{id:guid}/releases/search")]
    public async Task<ActionResult<OpenedReleasesDto>> SearchReleases(Guid id, [FromBody] MetadataBag metadata, [FromQuery] int page = 1)
    {
        var (series, handler) = await GetForManualRelease(id);
        var (releases, hasMore) = await searchService.SearchReleasePageForSeries(series, page, metadata, cancellationToken: HttpContext.RequestAborted);
        var opened = await handler.Open(releases, series, HttpContext.RequestAborted);

        return Ok(opened with { HasMore = hasMore });
    }

    [HttpPost("{id:guid}/releases/download")]
    public async Task<ActionResult<ReleaseHandlerResult>> DownloadReleases(Guid id, [FromBody] List<DownloadReleaseDto> downloads)
    {
        var (series, handler) = await GetForManualRelease(id);
        if (downloads.Any(d => d.Release.Provider != series.Provider)) return BadRequest();

        return Ok(await handler.Download(downloads, series, HttpContext.RequestAborted));
    }

    private async Task<(MonitoredSeriesSlimDto Series, IManualReleaseHandler Handler)> GetForManualRelease(Guid id)
    {
        var series = await unitOfWork.MonitoredSeriesRepository.GetSlimById(id, HttpContext.RequestAborted)
            ?? throw new NotFoundException();

        var handler = HttpContext.RequestServices.GetKeyedService<IManualReleaseHandler>(series.Provider);
        if (handler == null || !string.IsNullOrEmpty(series.ExternalId))
            throw new BadRequestException("Only series that download from Nyaa, without an external id, can pick files from a release");

        return (series, handler);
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
        var chapter = await unitOfWork.MonitoredSeriesRepository.GetChapter(id, chapterId, HttpContext.RequestAborted);
        if (chapter == null) return NotFound();

        if (chapter.Status == MonitoredChapterStatus.Locked)
        {
            return BadRequest();
        }

        chapter.Status = status;

        await unitOfWork.CommitAsync();

        return Ok();
    }

    [Authorize(Roles.ManageSettings)]
    [HttpPost("{id:guid}/{chapterId:guid}/buy")]
    public async Task<IActionResult> BuyChapter(Guid id, Guid chapterId, [FromQuery] int price)
    {
        await monitoredSeriesService.BuyChapter(id, chapterId, price, HttpContext.RequestAborted);

        return Ok();
    }

    /// <summary>
    /// Without a profile, the series uses the default one
    /// </summary>
    [HttpPost("{id:guid}/release-profile")]
    public async Task<IActionResult> SetReleaseProfile(Guid id, [FromQuery] Guid? profileId)
    {
        var series = await unitOfWork.MonitoredSeriesRepository.GetById(id, ct: HttpContext.RequestAborted);
        if (series == null) return NotFound();

        if (profileId is { } profile && !await unitOfWork.ReleaseProfileRepository.Exists(profile, HttpContext.RequestAborted))
            return NotFound();

        series.ReleaseProfileId = profileId;

        await unitOfWork.CommitAsync();

        return Ok();
    }

    [HttpGet("{id:guid}/covers")]
    public async Task<ActionResult<List<CoverDto>>> GetCovers(Guid id)
    {
        var series = await unitOfWork.MonitoredSeriesRepository.GetById(id, ct: HttpContext.RequestAborted);
        if (series == null) return NotFound();

        var covers = await coverService.GetCovers(series, HttpContext.RequestAborted);

        return Ok(mapper.Map<List<CoverDto>>(covers));
    }

    [HttpGet("{id:guid}/{chapterId:guid}/cover")]
    [OutputCache(PolicyName = CacheProfiles.OneWeek, VaryByRouteValueNames = ["id", "chapterId"], VaryByQueryKeys = ["v"])]
    public async Task<IActionResult> GetCover(Guid id, Guid chapterId)
    {
        var chapter = await unitOfWork.MonitoredSeriesRepository.GetChapter(id, chapterId, HttpContext.RequestAborted);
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

    [HttpPost("{id:guid}/upload")]
    [RequestSizeLimit(MaxFileSizeInBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxFileSizeInBytes)]
    public async Task<ActionResult<StagedUploadDto?>> Upload(Guid id, List<IFormFile> files, [FromForm] bool start = true,
        CancellationToken ct = default)
    {
        if (files.Count <= 0) return BadRequest();

        return Ok(await uploadService.UploadForMonitoredSeries(id, ToUploadFiles(files), start, ct));
    }

    [HttpPost("upload")]
    [RequestSizeLimit(MaxFileSizeInBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxFileSizeInBytes)]
    public async Task<ActionResult<StagedUploadDto?>> UploadForExternalId([FromForm] MetadataProvider provider,
        [FromForm] string externalId, [FromForm] string baseDir, List<IFormFile> files, [FromForm] bool start = true,
        [FromForm] MetadataKind kind = MetadataKind.Series, CancellationToken ct = default)
    {
        if (files.Count <= 0 || string.IsNullOrWhiteSpace(externalId) || string.IsNullOrEmpty(baseDir)) return BadRequest();

        return Ok(await uploadService.UploadForExternalId(provider, externalId, kind, baseDir, ToUploadFiles(files), start, ct));
    }

    /// <summary>
    /// Sets which release the files of chapters came from, so they can be upgraded
    /// </summary>
    [HttpPost("{id:guid}/origin")]
    public async Task<IActionResult> AssignOrigin(Guid id, [FromBody] AssignOriginDto dto, [FromServices] IUpgradeService upgradeService)
    {
        await upgradeService.AssignOrigin(id, dto, HttpContext.RequestAborted);

        return Ok();
    }

    [HttpPost("upload/{droppedContentId:guid}/start")]
    public async Task<IActionResult> StartUpload(Guid droppedContentId, [FromBody] List<UpdateDownloadFileMarkersDto> files)
    {
        await uploadService.Start(droppedContentId, files, HttpContext.RequestAborted);

        return Ok();
    }

    [HttpDelete("upload/{droppedContentId:guid}")]
    public async Task<IActionResult> CancelUpload(Guid droppedContentId)
    {
        await uploadService.Cancel(droppedContentId, HttpContext.RequestAborted);

        return Ok();
    }

    private static List<UploadFile> ToUploadFiles(List<IFormFile> files)
        => files.Select(f => new UploadFile(f.FileName, f.Length, f.OpenReadStream())).ToList();

}
