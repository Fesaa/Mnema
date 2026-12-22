using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Mnema.API.Content.Releases;
using Mnema.API.Data;
using Mnema.Models.DTOs.Content;
using Mnema.Models.Internal;

namespace Mnema.Server.Controllers;

public class ReleaseProfilesController(IUnitOfWork unitOfWork, IReleaseProfileService releaseProfileService) : BaseApiController
{
    [HttpGet]
    public async Task<ActionResult<List<ReleaseProfileDto>>> GetProfiles()
    {
        return Ok(await unitOfWork.ReleaseProfileRepository.GetAllDtos(HttpContext.RequestAborted));
    }

    /// <summary>
    /// Creates the profile if it has no id, updates it otherwise
    /// </summary>
    [HttpPost]
    [Authorize(Roles.ManageSettings)]
    public async Task<ActionResult<Guid>> SaveProfile([FromBody] ReleaseProfileDto dto)
    {
        return Ok(await releaseProfileService.Save(dto, HttpContext.RequestAborted));
    }

    /// <summary>
    /// Series using the profile go back to the default one
    /// </summary>
    [HttpDelete("{id:guid}")]
    [Authorize(Roles.ManageSettings)]
    public async Task<IActionResult> DeleteProfile(Guid id)
    {
        await unitOfWork.ReleaseProfileRepository.DeleteById(id, HttpContext.RequestAborted);

        return Ok();
    }

    /// <summary>
    /// Scores a name with a profile that doesn't have to be saved
    /// </summary>
    [HttpPost("test")]
    [Authorize(Roles.ManageSettings)]
    public ActionResult<ReleaseProfileTestResultDto> TestProfile([FromBody] TestReleaseProfileDto dto)
    {
        return Ok(releaseProfileService.Test(dto));
    }

    [HttpGet("groups")]
    public async Task<ActionResult<List<string>>> GetKnownGroups()
    {
        return Ok(await releaseProfileService.GetKnownGroups(HttpContext.RequestAborted));
    }
}
