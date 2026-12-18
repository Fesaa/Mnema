using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Mnema.API.Metadata;
using Mnema.API.Metrics;
using Mnema.Common;
using Mnema.Common.Metrics;
using Mnema.Metadata.Mangabaka;
using Mnema.Models.DTOs;
using Mnema.Models.DTOs.External;
using Mnema.Models.Enums;
using Mnema.Models.Internal;
using Mnema.Models.Publication;

namespace Mnema.Server.Controllers;

public class MetadataController(
    IServiceProvider serviceProvider,
    SearchMetrics searchMetrics,
    ApplicationConfiguration applicationConfiguration,
    IConfiguration configuration): BaseApiController
{

    [HttpGet("status")]
    public ActionResult<MetadataStatusDto> GetStatus()
    {
        return Ok(new MetadataStatusDto
        {
            MangabakaReady = MangabakaScheduler.IsReady(applicationConfiguration),
            HardcoverConfigured = !string.IsNullOrEmpty(configuration.GetSection("Authentication").GetValue<string>("Hardcover")),
        });
    }

    [HttpGet("get-series")]
    public async Task<ActionResult<Series>> GetSeriesMetadataById([FromQuery] MetadataProvider provider, [FromQuery] string externalId)
    {
        var metadataService = serviceProvider.GetKeyedService<IMetadataProviderService>(provider);
        if (metadataService == null)
            return NotFound();

        return Ok(await metadataService.GetSeries(externalId, MetadataBag.Empty, HttpContext.RequestAborted));
    }

    [HttpGet("get-covers")]
    public async Task<ActionResult<List<Cover>>> GetSeriesMetadataByMangaBakaId([FromQuery] MetadataProvider provider,
        [FromQuery] string externalId)
    {
        var metadataService = serviceProvider.GetKeyedService<IMetadataProviderService>(provider);
        if (metadataService == null)
            return NotFound();

        return Ok(await metadataService.GetCovers(externalId, HttpContext.RequestAborted));
    }

    [HttpGet("mangabaka-collections")]
    public async Task<ActionResult<List<MangabakaCollectionDto>>> GetMangabakaCollections([FromQuery] string externalId)
    {
        var mangabakaService = serviceProvider.GetService<IMangabakaMetadataService>();
        if (mangabakaService == null)
            return NotFound();

        return Ok(await mangabakaService.GetCollections(externalId, HttpContext.RequestAborted));
    }

    [HttpPost("resolve-series")]
    public async Task<ActionResult<Series?>> ResolveSeries([FromQuery] Provider provider, [FromBody] MetadataBag metadata)
    {
        var metadataResolver = serviceProvider.GetService<IMetadataResolver>();
        if (metadataResolver == null)
            return NotFound();

        return Ok(await metadataResolver.ResolveSeriesAsync(provider, metadata, HttpContext.RequestAborted));
    }

    [HttpGet("search")]
    public async Task<ActionResult<List<MetadataSearchResult>>> SearchSeries([FromQuery] MetadataProvider provider,
        [FromQuery] string query, [FromQuery] PaginationParams pagingParams, [FromQuery] MetadataKind kind = MetadataKind.Series)
    {
        var metadataService = serviceProvider.GetKeyedService<IMetadataProviderService>(provider);
        if (metadataService == null)
            return NotFound();

        if (kind == MetadataKind.Book && metadataService is not IBookMetadataProviderService)
            return BadRequest($"{provider} has no standalone books");

        return Ok(await MnemaMetrics.TimeAsync(
            () => metadataService.Search(new MetadataSearchDto(query, kind), pagingParams, HttpContext.RequestAborted),
            (ex, elapsed) => searchMetrics.RecordMetadataSearch(provider, ex, elapsed)));
    }



}
