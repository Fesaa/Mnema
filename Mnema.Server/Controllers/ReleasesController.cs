using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Mnema.API.Data;
using Mnema.Common;
using Mnema.Models.DTOs.Content;
using Mnema.Models.Entities.Content;
using Mnema.Models.Internal;

namespace Mnema.Server.Controllers;

[Authorize(Roles.ManageSettings)]
public class ReleasesController(IUnitOfWork unitOfWork): BaseApiController
{

    [HttpGet("releases")]
    public async Task<ActionResult<PagedList<AcquiredReleaseDto>>> GetReleases(
        [FromQuery] PaginationParams paginationParams,
        [FromQuery] string? query = null,
        [FromQuery] AcquisitionState? state = null)
    {
        return Ok(await unitOfWork.AcquiredReleaseRepository.GetReleases(query, state, paginationParams, HttpContext.RequestAborted));
    }

    [HttpGet("state-counts")]
    public async Task<ActionResult<List<AcquisitionStateCountDto>>> GetStateCounts([FromQuery] string? query = null)
    {
        return Ok(await unitOfWork.AcquiredReleaseRepository.GetStateCounts(query, HttpContext.RequestAborted));
    }

    [HttpDelete("{uuid:guid}")]
    public async Task<IActionResult> Delete(Guid uuid)
    {
        await unitOfWork.AcquiredReleaseRepository.Delete(uuid, HttpContext.RequestAborted);

        return Ok();
    }


}
