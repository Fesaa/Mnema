using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Mnema.API.Settings;
using Mnema.Common;
using Mnema.Models.DTOs.External;

namespace Mnema.Server.Controllers;

public class VersionController(IVersionService versionService): BaseApiController
{

    /// <summary>
    /// Gets the currently running version
    /// </summary>
    /// <returns></returns>
    [HttpGet]
    public ActionResult<Version> GetVersion()
    {
        return Ok(BuildInfo.Version);
    }

    /// <summary>
    /// Get upcoming and past 5 releases. Only shows nightly if you're on nightly
    /// </summary>
    /// <returns></returns>
    [HttpGet("releases")]
    public async Task<ActionResult<List<ReleaseInfoDto>>> GetReleases()
    {
        return Ok(await versionService.GetReleaseInfosAsync(HttpContext.RequestAborted));
    }

}
