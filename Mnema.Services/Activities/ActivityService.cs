using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Mnema.API.Activities;
using Mnema.API.Notifications;
using Mnema.Models.DTOs;
using Mnema.Models.Enums;

namespace Mnema.Services.Activities;

internal sealed class ActivityService(ILogger<ActivityService> logger, IMessageService messageService) : IActivityService
{
    /// <summary>
    /// Per category, so frequent activities don't push out the others
    /// </summary>
    internal const int MaxFinishedPerCategory = 5;

    private readonly Lock _lock = new();
    private readonly Dictionary<Guid, Activity> _running = [];
    private readonly List<ActivityDto> _finished = [];

    public IActivity Start(ActivityCategory category, string title, string description = "", ActivityStages? stages = null)
    {
        var activity = new Activity(new ActivityDto
        {
            Id = Guid.NewGuid(),
            Category = category,
            Title = title,
            Description = description,
            StageWeights = (stages ?? ActivityStages.Single).Weights,
            StartedUtc = DateTime.UtcNow,
        }, Publish, OnFinished);

        lock (_lock)
        {
            _running[activity.Current.Id] = activity;
        }

        return activity;
    }

    public IReadOnlyList<ActivityDto> GetActivities()
    {
        lock (_lock)
        {
            return [.. _running.Values.Select(a => a.Current), .. _finished];
        }
    }

    public void DismissActivity(Guid activityId)
    {
        lock (_lock)
        {
            _finished.RemoveAll(a => a.Id == activityId);
        }
    }

    private void OnFinished(ActivityDto activity)
    {
        lock (_lock)
        {
            _running.Remove(activity.Id);
            _finished.Add(activity);

            if (_finished.Count(a => a.Category == activity.Category) > MaxFinishedPerCategory)
                _finished.RemoveAt(_finished.FindIndex(a => a.Category == activity.Category));
        }
    }

    private async Task Publish(ActivityDto activity)
    {
        try
        {
            await messageService.ActivityUpdated(activity);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to send update for activity {Title}", activity.Title);
        }
    }
}
