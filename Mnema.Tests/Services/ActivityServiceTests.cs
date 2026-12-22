using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Mnema.API.Activities;
using Mnema.API.Notifications;
using Mnema.Models.DTOs;
using Mnema.Models.Enums;
using Mnema.Services.Activities;
using NSubstitute;

namespace Mnema.Tests.Services;

public class ActivityServiceTests
{
    private readonly ConcurrentQueue<(ActivityDto Dto, long At)> _sent = [];
    private readonly IMessageService _messages = Substitute.For<IMessageService>();
    private readonly ActivityService _service;

    public ActivityServiceTests()
    {
        _messages.ActivityUpdated(Arg.Any<ActivityDto>()).Returns(call =>
        {
            _sent.Enqueue((call.Arg<ActivityDto>(), Environment.TickCount64));
            return Task.CompletedTask;
        });
        _service = new ActivityService(Substitute.For<ILogger<ActivityService>>(), _messages);
    }

    private List<ActivityDto> Sent => _sent.Select(s => s.Dto).ToList();

    private IActivity Start(ActivityStages? stages = null, ActivityCategory category = ActivityCategory.Metadata)
        => _service.Start(category, "Title", stages: stages);

    [Fact]
    public async Task DisposedWithoutResult_IsFailed()
    {
        await using (Start()) { }

        Assert.Equal(ActivityStatus.Failed, Sent[^1].Status);
        Assert.NotNull(Sent[^1].FinishedUtc);
    }

    [Fact]
    public async Task OnlyFirstResultCounts()
    {
        await using (var activity = Start())
        {
            activity.Success("Done");
            activity.Failed("Nope");
            activity.Update("Late");
        }

        var last = Sent[^1];
        Assert.Equal(ActivityStatus.Succeeded, last.Status);
        Assert.Equal("Done", last.Description);
        Assert.Single(Sent, s => s.Status != ActivityStatus.Running);
    }

    [Fact]
    public async Task Updates_AreThrottled_AndLatestIsSent()
    {
        await using (var activity = Start())
        {
            for (var i = 1; i <= 60; i++)
            {
                activity.Update($"{i}", stageProgress: i / 100f);
                await Task.Delay(10);
            }

            await Task.Delay(Activity.UpdateInterval * 2);
            Assert.Equal("60", Sent[^1].Description);

            activity.Success("Done");
        }

        // Everything but the final state respects the interval. Leaves some room for timer precision
        var running = _sent.Where(s => s.Dto.Status == ActivityStatus.Running).Select(s => s.At).ToList();
        Assert.All(running.Zip(running.Skip(1)), p => Assert.True(p.Second - p.First >= 230));
        Assert.Equal(Sent.Select(s => s.Revision).Order(), Sent.Select(s => s.Revision));
    }

    [Fact]
    public async Task Update_KeepsWhatIsLeftOut_AndResetsProgressOnNewStage()
    {
        await using var activity = Start(3);

        activity.Update("First", stageProgress: 0.5f);
        activity.Update(stageProgress: 0.6f);
        var current = Assert.Single(_service.GetActivities());
        Assert.Equal("First", current.Description);
        Assert.Equal(0.6f, current.StageProgress);

        activity.Update(stage: 2);
        current = Assert.Single(_service.GetActivities());
        Assert.Equal(2, current.Stage);
        Assert.Null(current.StageProgress);

        activity.Update(stage: 9, stageProgress: 4f);
        current = Assert.Single(_service.GetActivities());
        Assert.Equal(3, current.Stage);
        Assert.Equal(1f, current.StageProgress);
    }

    [Fact]
    public async Task FailingToSend_DoesNotBreakTheActivity()
    {
        _messages.ActivityUpdated(Arg.Any<ActivityDto>()).Returns(Task.FromException(new InvalidOperationException()));

        await using (var activity = Start())
            activity.Success("Done");

        Assert.Equal(ActivityStatus.Succeeded, Assert.Single(_service.GetActivities()).Status);
    }

    [Fact]
    public async Task OnlyKeepsMostRecentFinished_PerCategory()
    {
        await using (var activity = Start())
            activity.Success("Metadata");

        for (var i = 0; i < ActivityService.MaxFinishedPerCategory + 2; i++)
        {
            await using var activity = Start(category: ActivityCategory.Releases);
            activity.Success($"{i}");
        }

        var activities = _service.GetActivities();
        Assert.Equal(["Metadata", "2", "3", "4", "5", "6"], activities.Select(a => a.Description));
    }

    [Fact]
    public void Stages_AreNormalised()
    {
        Assert.Equal([0.25f, 0.25f, 0.25f, 0.25f], ActivityStages.Equal(4).Weights);
        Assert.Equal([0.75f, 0.25f], ActivityStages.Weighted(3, 1).Weights);

        Assert.Throws<ArgumentOutOfRangeException>(() => ActivityStages.Equal(0));
        Assert.Throws<ArgumentException>(() => ActivityStages.Weighted());
        Assert.Throws<ArgumentException>(() => ActivityStages.Weighted(1, 0));
    }
}
