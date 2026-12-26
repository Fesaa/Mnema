using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Mnema.API.Content.Downloads;
using Mnema.API.Content.Providers;
using Mnema.API.Data;
using Mnema.API.Metadata;
using Mnema.API.Search;
using Mnema.API.Settings;
using Mnema.Common;
using Mnema.Models.DTOs.Content;
using Mnema.Models.DTOs.UI;
using Mnema.Models.Entities.Content;
using Mnema.Models.Enums;
using Mnema.Models.External;
using Mnema.Models.Publication;

namespace Mnema.Server.Controllers;

public class ContentController(
    IUnitOfWork unitOfWork,
    ISearchService searchService,
    IUrlParserService urlParserService,
    IDownloadService downloadService,
    IServiceProvider serviceProvider,
    IMetadataService metadataService,
    IProviderSettingsService providerSettingsService) : BaseApiController
{
    [HttpGet("is-configured")]
    public async Task<ActionResult<bool>> IsConfigured([FromQuery] Provider provider)
    {
        return Ok(await providerSettingsService.IsConfigured(provider, HttpContext.RequestAborted));
    }

    [HttpPost("search")]
    public async Task<PagedList<SearchResult>> Search(SearchRequest searchRequest, [FromQuery] PaginationParams? pagination)
    {
        pagination ??= PaginationParams.Default;

        var results = await searchService.Search(searchRequest, pagination, HttpContext.RequestAborted);
        var items = results.Items.ToList();
        var ids = items.Select(i => i.Id).ToList();

        var monitoredSeries = await unitOfWork.MonitoredSeriesRepository
            .GetIdsByExternalIds(ids, searchRequest.Provider, HttpContext.RequestAborted);

        foreach (var item in items)
        {
            if (monitoredSeries.TryGetValue(item.Id, out var monitoredIds))
            {
                item.MonitoredSeriesId = monitoredIds[0];
            }
        }

        results.Items = items;

        return results;
    }

    [HttpGet("recently-updated")]
    public async Task<ActionResult<IList<FeedRelease>>> GetRecentlyUpdated([FromQuery] Provider provider)
    {
        var repository = serviceProvider.GetKeyedService<IContentRepository>(provider);
        if (repository == null)
            return NotFound();

        return Ok(await repository.GetRecentlyUpdated(HttpContext.RequestAborted));
    }

    [HttpGet("series-info")]
    public async Task<ActionResult<Series>> GetSeriesInfo(
        [FromQuery] Provider provider,
        [FromQuery] string id,
        [FromQuery] ContentFormat contentFormat = ContentFormat.Manga,
        [FromQuery] Format format = Format.Archive
        )
    {
        var repository = serviceProvider.GetKeyedService<IRepository>(provider);
        if (repository == null)
            return NotFound();

        var metadata = new MetadataBag();
        metadata.SetKey(RequestConstants.FormatKey, format);
        metadata.SetKey(RequestConstants.ContentFormatKey, contentFormat);
        metadata.SetKey(RequestConstants.AllowPartialChapterData, true);

        var request = new DownloadRequestDto
        {
            Provider = provider,
            Id = id,
            BaseDir = string.Empty,
            TempTitle = string.Empty,
            Metadata = metadata,
        };

        return Ok(await repository.SeriesInfo(request, HttpContext.RequestAborted));
    }

    [HttpGet("parse-url")]
    public async Task<ActionResult<ParsedSeriesUrlDto>> ParseUrl([FromQuery] string url)
    {
        if (string.IsNullOrWhiteSpace(url)) return BadRequest();

        var parsed = await urlParserService.ParseUrl(url, HttpContext.RequestAborted);
        if (parsed is null) return NotFound();

        return Ok(parsed);
    }

    [HttpGet("chapter-urls")]
    public async Task<ActionResult<List<DownloadUrl>>> GetChapterUrls([FromQuery] Provider provider,
        [FromQuery] string id)
    {
        var repository = serviceProvider.GetKeyedService<IRepository>(provider);
        if (repository == null)
            return NotFound();

        var chapter = new Chapter
        {
            Id = id,
            Title = string.Empty,
            VolumeMarker = string.Empty,
            ChapterMarker = string.Empty,
            Tags = [],
            People = [],
            TranslationGroups = []
        };

        return Ok(await repository.ChapterUrls(new MetadataBag(), chapter, HttpContext.RequestAborted));
    }

    [HttpGet("comic-info")]
    public async Task<ActionResult<ComicInfo>> GetComicInfo([FromQuery] Provider provider, [FromQuery] string id, [FromQuery] string chapterId)
    {
        var repository = serviceProvider.GetKeyedService<IRepository>(provider);
        if (repository == null)
            return NotFound();

        var request = new DownloadRequestDto
        {
            Provider = provider,
            Id = id,
            BaseDir = string.Empty,
            TempTitle = string.Empty,
            Metadata = new MetadataBag(),
        };

        var series = await repository.SeriesInfo(request, HttpContext.RequestAborted);
        var chapter = series.Chapters.FirstOrDefault(c => c.Id == chapterId);
        if (chapter == null) return NotFound();

        var pref = await unitOfWork.SettingsRepository.GetPreferencesAsync(HttpContext.RequestAborted);


        var ci = metadataService.CreateComicInfo(pref, request, series.Title, series, chapter);

        return Ok(ci);
    }

    [HttpPost("download")]
    public async Task<IActionResult> Download(DownloadRequestDto request)
    {
        // Not up to the client, always start a new release
        request.AcquiredReleaseId = null;

        await downloadService.StartDownload(request);

        return Ok();
    }

    [HttpGet("form")]
    public ActionResult<FormDefinition> GetForm()
    {
        return Ok(new FormDefinition
        {
            Key = "downloads.download-modal",
            Controls = [
                new DirectoryFieldDefinition
                {
                    Key = "dir",
                    Field = "baseDir",
                    Validators = FormValidatorsBuilder.Required,
                },
                new SwitchFieldDefinition
                {
                    Key = "start-immediately",
                    Field = "startImmediately",
                    DefaultValue = true,
                }
            ]
        });
    }

    [HttpGet("stats")]
    public async Task<ActionResult<IEnumerable<DownloadInfo>>> Stats()
    {
        return Ok(await downloadService.GetCurrentContent());
    }

    [HttpPost("stop")]
    public async Task<IActionResult> Stop(StopRequestDto request)
    {
        await downloadService.CancelDownload(request);

        return Ok();
    }

    [HttpPost("message")]
    public async Task<ActionResult<MessageDto>> RelayMessage(MessageDto message)
    {
        var contentManager = serviceProvider.GetKeyedService<IContentManager>(message.Provider);
        if (contentManager == null)
            return NotFound();

        return Ok(await contentManager.RelayMessage(message, HttpContext.RequestAborted));
    }

    [HttpGet("files")]
    public async Task<ActionResult<DownloadFilesDto>> GetFiles(
        [FromQuery] Provider provider, [FromQuery] string contentId)
    {
        if (serviceProvider.GetKeyedService<IContentManager>(provider) is not IContentFileManager fileManager)
            return NotFound();

        return Ok(await fileManager.GetFiles(contentId, HttpContext.RequestAborted));
    }

    [HttpPut("files")]
    public async Task<IActionResult> UpdateFiles(
        [FromQuery] Provider provider, [FromQuery] string contentId,
        [FromBody] List<UpdateDownloadFileMarkersDto> files)
    {
        if (serviceProvider.GetKeyedService<IContentManager>(provider) is not IContentFileManager fileManager)
            return NotFound();

        await fileManager.UpdateFileMarkers(contentId, files, HttpContext.RequestAborted);

        return Ok();
    }
}
