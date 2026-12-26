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
public class ChapterPurchasesController(IUnitOfWork unitOfWork): BaseApiController
{

    [HttpGet]
    public async Task<ActionResult<PagedList<ChapterPurchaseDto>>> GetPurchases(
        [FromQuery] PaginationParams paginationParams,
        [FromQuery] string? query = null,
        [FromQuery] ChapterPurchaseState? state = null)
    {
        return Ok(await unitOfWork.ChapterPurchaseRepository.GetPurchases(query, state, paginationParams, HttpContext.RequestAborted));
    }

    [HttpGet("state-counts")]
    public async Task<ActionResult<List<ChapterPurchaseStateCountDto>>> GetStateCounts([FromQuery] string? query = null)
    {
        return Ok(await unitOfWork.ChapterPurchaseRepository.GetStateCounts(query, HttpContext.RequestAborted));
    }

}
