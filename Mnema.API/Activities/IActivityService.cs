using System;
using System.Collections.Generic;
using Mnema.Models.DTOs;
using Mnema.Models.Enums;

namespace Mnema.API.Activities;

public interface IActivityService
{
    IActivity Start(ActivityCategory category, string title, string description = "", ActivityStages? stages = null);

    IReadOnlyList<ActivityDto> GetActivities();

    void DismissActivity(Guid activityId);
}
