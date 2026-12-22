using System;
using System.Collections.Generic;
using Microsoft.AspNetCore.Mvc;
using Mnema.API.Activities;
using Mnema.Models.DTOs;

namespace Mnema.Server.Controllers;

public class ActivitiesController(IActivityService activityService) : BaseApiController
{
    [HttpGet]
    public ActionResult<IReadOnlyList<ActivityDto>> GetActivities()
    {
        return Ok(activityService.GetActivities());
    }

    [HttpDelete("{id:guid}")]
    public ActionResult DeleteActivity(Guid id)
    {
        activityService.DismissActivity(id);
        return Ok();
    }
}
