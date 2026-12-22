using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Mnema.API.Data;
using Mnema.Common;
using Mnema.Models.DTOs.Content;
using Mnema.Models.Internal;

namespace Mnema.Server.Controllers;

[Authorize(Roles.ManageSettings)]
public class ReleasesController(IUnitOfWork unitOfWork): BaseApiController
{

    [HttpGet("releases")]
    public async Task<ActionResult<PagedList<ContentReleaseDto>>> GetReleases([FromQuery] PaginationParams paginationParams, [FromQuery] string? query = null)
    {
        return Ok(await unitOfWork.AcquiredReleaseRepository.GetReleases(query, paginationParams, HttpContext.RequestAborted));
    }

    [HttpDelete("{uuid:guid}")]
    public async Task<IActionResult> Delete(Guid uuid)
    {
        await unitOfWork.AcquiredReleaseRepository.Delete(uuid, HttpContext.RequestAborted);

        return Ok();
    }


}
