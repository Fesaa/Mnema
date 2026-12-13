using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Hangfire;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Mnema.API.Content.Scanning;
using Mnema.API.Data;
using Mnema.API.Monitoring;
using Mnema.Common;
using Mnema.Models.DTOs.Content;
using Mnema.Models.DTOs.Scanner;
using Mnema.Models.DTOs.UI;
using Mnema.Models.Entities.Content;
using Mnema.Models.Enums;
using Mnema.Models.Internal;

namespace Mnema.Server.Controllers;

[Authorize(Roles.ImportRuns)]
public class ImportRunController(
    ILogger<ImportRunController> logger,
    IUnitOfWork unitOfWork,
    IMonitoredSeriesService monitoredSeriesService,
    IImportReviewService importReviewService,
    IImportRunService importRunService,
    IDirectoryImporter directoryImporter): BaseApiController
{

    [HttpPost("start-import-run")]
    public IActionResult StartImportRun([FromBody] StartScanDto dto)
    {
        if (dto.RootDir.Contains(".."))
        {
            return BadRequest();
        }

        BackgroundJob.Enqueue<IDirectoryImporter>(s => s.ImportRoot(dto.RootDir, CancellationToken.None));

        return Ok();
    }

    [HttpGet("integrations")]
    public async Task<List<IntegrationType>> GetImportableIntegrations()
    {
        return await importRunService.GetImportableIntegrations(HttpContext.RequestAborted);
    }

    [HttpGet("integration/{type}/form")]
    public async Task<FormDefinition> GetImportForm(IntegrationType type)
    {
        return await importRunService.GetImportForm(type, HttpContext.RequestAborted);
    }

    [HttpPost("integration/{type}/start")]
    public async Task<IActionResult> StartIntegrationImport(IntegrationType type, [FromBody] MetadataBag metadata)
    {
        await importRunService.StartIntegrationImport(type, metadata, HttpContext.RequestAborted);

        return Ok();
    }

    [HttpPost("{id:guid}/auto-accept-exact")]
    public async Task<ImportAllResultDto> AutoAcceptExact(Guid id)
    {
        return await importReviewService.AutoAcceptExactImports(id, HttpContext.RequestAborted);
    }

    [HttpPost("reject-many")]
    public async Task<BulkImportResultDto> RejectMany([FromBody] BulkImportCandidatesDto dto)
    {
        return await importReviewService.RejectImports(dto.Ids, HttpContext.RequestAborted);
    }

    [HttpPost("auto-accept-many")]
    public async Task<BulkImportResultDto> AutoAcceptMany([FromBody] BulkImportCandidatesDto dto)
    {
        return await importReviewService.AutoAcceptImports(dto.Ids, HttpContext.RequestAborted);
    }

    [HttpGet("paged")]
    public async Task<PagedList<ImportRunShallowDto>> GetShallowPaged([FromQuery] PaginationParams paginationParams)
    {
        return await unitOfWork.ImportRunRepository.GetShallowScansPaged(paginationParams, HttpContext.RequestAborted);
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<ImportRunShallowDto?>> GetById(Guid id)
    {
        var scan = await unitOfWork.ImportRunRepository.GetShallowScan(id, HttpContext.RequestAborted);
        if (scan == null) return NotFound();

        return Ok(scan);
    }

    [HttpGet("{id:guid}/results")]
    public async Task<PagedList<ImportCandidateDto>> GetResults(Guid id,
        [FromQuery] PaginationParams paginationParams, [FromQuery] ImportCandidateStatus? status, [FromQuery] ImportMatchConfidence? matchConfidence, [FromQuery] string? search)
    {
        return await unitOfWork.ImportRunRepository.GetResultsPaged(id, status, matchConfidence, search, paginationParams, HttpContext.RequestAborted);
    }

    [HttpGet("{id:guid}/errors")]
    public async Task<PagedList<ImportRunErrorDto>> GetErrors(Guid id,
        [FromQuery] PaginationParams paginationParams)
    {
        return await unitOfWork.ImportRunRepository.GetImportRunErrorsPaged(id, paginationParams, HttpContext.RequestAborted);
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id)
    {
        await unitOfWork.ImportRunRepository.DeleteById(id);

        return Ok();
    }

    [HttpPost("{id:guid}/reject")]
    public async Task<IActionResult> Reject(Guid id)
    {
        await importReviewService.RejectImport(id, HttpContext.RequestAborted);

        return Ok();
    }

    [HttpPost("{id:guid}/restore")]
    public async Task<IActionResult> Restore(Guid id)
    {
        await importReviewService.RestoreImport(id, HttpContext.RequestAborted);

        return Ok();
    }

    [HttpPost("{id:guid}/update")]
    public async Task<IActionResult> UpdateImportCandidate(Guid id, [FromBody] UpdateImportCandidateDto dto)
    {
        await importReviewService.UpdateImport(id, dto, HttpContext.RequestAborted);

        return Ok();
    }

    [HttpPost("{id:guid}/auto-accept")]
    public async Task<IActionResult> AutoAccept(Guid id)
    {
        await importReviewService.AutoAcceptImport(id, HttpContext.RequestAborted);

        return Ok();
    }

    [HttpPost("{id:guid}/accept")]
    public async Task<IActionResult> Accept(Guid id, [FromBody] CreateOrUpdateMonitoredSeriesDto dto)
    {
        await importReviewService.AcceptImport(id, dto, HttpContext.RequestAborted);

        return Ok();
    }

    [HttpDelete("error/{id:guid}/dismiss")]
    public async Task<IActionResult> DismissError(Guid id)
    {
        await unitOfWork.ImportRunRepository.DeleteError(id, HttpContext.RequestAborted);

        return Ok();
    }

    [HttpPost("error/{id:guid}/retry")]
    public async Task<IActionResult> Retry(Guid id)
    {
        await directoryImporter.Retry(id, HttpContext.RequestAborted);

        return Ok();
    }



}
