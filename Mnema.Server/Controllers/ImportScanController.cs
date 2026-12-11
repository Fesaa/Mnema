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

[Authorize(Roles.ImportScans)]
public class ImportScanController(
    ILogger<ImportScanController> logger,
    IUnitOfWork unitOfWork,
    IMonitoredSeriesService monitoredSeriesService,
    IImportScanService importScanService,
    IScannerService scannerService): BaseApiController
{

    [HttpPost("start-import-scan")]
    public IActionResult StartImportScan([FromBody] StartScanDto dto)
    {
        if (dto.RootDir.Contains(".."))
        {
            return BadRequest();
        }

        BackgroundJob.Enqueue<IScannerService>(s => s.ScanRoot(dto.RootDir, CancellationToken.None));

        return Ok();
    }

    [HttpGet("integrations")]
    public async Task<List<IntegrationType>> GetImportableIntegrations()
    {
        return await importScanService.GetImportableIntegrations(HttpContext.RequestAborted);
    }

    [HttpGet("integration/{type}/form")]
    public async Task<FormDefinition> GetImportForm(IntegrationType type)
    {
        return await importScanService.GetImportForm(type, HttpContext.RequestAborted);
    }

    [HttpPost("integration/{type}/start")]
    public async Task<IActionResult> StartIntegrationImport(IntegrationType type, [FromBody] MetadataBag metadata)
    {
        await importScanService.StartIntegrationImport(type, metadata, HttpContext.RequestAborted);

        return Ok();
    }

    [HttpPost("{id:guid}/auto-accept-exact")]
    public async Task<ImportAllResultDto> AutoAcceptExact(Guid id)
    {
        return await importScanService.AutoAcceptExactImports(id, HttpContext.RequestAborted);
    }

    [HttpPost("reject-many")]
    public async Task<BulkImportResultDto> RejectMany([FromBody] BulkImportScanResultsDto dto)
    {
        return await importScanService.RejectImports(dto.Ids, HttpContext.RequestAborted);
    }

    [HttpPost("skip-many")]
    public async Task<BulkImportResultDto> SkipMany([FromBody] BulkImportScanResultsDto dto)
    {
        return await importScanService.SkipImports(dto.Ids, HttpContext.RequestAborted);
    }

    [HttpPost("auto-accept-many")]
    public async Task<BulkImportResultDto> AutoAcceptMany([FromBody] BulkImportScanResultsDto dto)
    {
        return await importScanService.AutoAcceptImports(dto.Ids, HttpContext.RequestAborted);
    }

    [HttpGet("paged")]
    public async Task<PagedList<ImportScanShallowDto>> GetShallowPaged([FromQuery] PaginationParams paginationParams)
    {
        return await unitOfWork.ImportScanRepository.GetShallowScansPaged(paginationParams, HttpContext.RequestAborted);
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<ImportScanShallowDto?>> GetById(Guid id)
    {
        var scan = await unitOfWork.ImportScanRepository.GetShallowScan(id, HttpContext.RequestAborted);
        if (scan == null) return NotFound();

        return Ok(scan);
    }

    [HttpGet("{id:guid}/results")]
    public async Task<PagedList<ImportScanResultDto>> GetResults(Guid id,
        [FromQuery] PaginationParams paginationParams, [FromQuery] ImportResultStatus? status, [FromQuery] ImportMatchConfidence? matchConfidence, [FromQuery] string? search)
    {
        return await unitOfWork.ImportScanRepository.GetResultsPaged(id, status, matchConfidence, search, paginationParams, HttpContext.RequestAborted);
    }

    [HttpGet("{id:guid}/errors")]
    public async Task<PagedList<ImportErrorDto>> GetErrors(Guid id,
        [FromQuery] PaginationParams paginationParams)
    {
        return await unitOfWork.ImportScanRepository.GetImportErrorsPaged(id, paginationParams, HttpContext.RequestAborted);
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id)
    {
        await unitOfWork.ImportScanRepository.DeleteById(id);

        return Ok();
    }

    [HttpPost("{id:guid}/reject")]
    public async Task<IActionResult> Reject(Guid id)
    {
        await importScanService.RejectImport(id, HttpContext.RequestAborted);

        return Ok();
    }

    [HttpPost("{id:guid}/skip")]
    public async Task<IActionResult> Skip(Guid id)
    {
        await importScanService.SkipImport(id, HttpContext.RequestAborted);

        return Ok();
    }

    [HttpPost("{id:guid}/restore")]
    public async Task<IActionResult> Restore(Guid id)
    {
        await importScanService.RestoreImport(id, HttpContext.RequestAborted);

        return Ok();
    }

    [HttpPost("{id:guid}/update")]
    public async Task<IActionResult> UpdateImportScanResult(Guid id, [FromBody] UpdateImportScanResultDto dto)
    {
        await importScanService.UpdateImport(id, dto, HttpContext.RequestAborted);

        return Ok();
    }

    [HttpPost("{id:guid}/auto-accept")]
    public async Task<IActionResult> AutoAccept(Guid id)
    {
        await importScanService.AutoAcceptImport(id, HttpContext.RequestAborted);

        return Ok();
    }

    [HttpPost("{id:guid}/accept")]
    public async Task<IActionResult> Accept(Guid id, [FromBody] CreateOrUpdateMonitoredSeriesDto dto)
    {
        await importScanService.AcceptImport(id, dto, HttpContext.RequestAborted);

        return Ok();
    }

    [HttpDelete("error/{id:guid}/dismiss")]
    public async Task<IActionResult> DismissError(Guid id)
    {
        await unitOfWork.ImportScanRepository.DeleteError(id, HttpContext.RequestAborted);

        return Ok();
    }

    [HttpPost("error/{id:guid}/retry")]
    public async Task<IActionResult> Retry(Guid id)
    {
        await scannerService.Retry(id, HttpContext.RequestAborted);

        return Ok();
    }



}
