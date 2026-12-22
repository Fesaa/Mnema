using System;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Mnema.API.Activities;
using Mnema.Models.DTOs;
using Mnema.Models.Enums;

namespace Mnema.Services.Activities;

internal sealed class Activity : IActivity
{
    internal static readonly TimeSpan UpdateInterval = TimeSpan.FromMilliseconds(250);

    private readonly Lock _lock = new();
    private readonly CancellationTokenSource _finished = new();
    private readonly Func<ActivityDto, Task> _publish;
    private readonly Action<ActivityDto> _onFinished;
    private readonly Task _publishLoop;

    private readonly Channel<ActivityDto> _pending = Channel.CreateBounded<ActivityDto>(new BoundedChannelOptions(1)
    {
        FullMode = BoundedChannelFullMode.DropOldest,
        SingleReader = true,
    });

    private volatile ActivityDto _current;

    public ActivityDto Current => _current;

    public Activity(ActivityDto initial, Func<ActivityDto, Task> publish, Action<ActivityDto> onFinished)
    {
        _current = initial;
        _publish = publish;
        _onFinished = onFinished;

        _pending.Writer.TryWrite(initial);
        _publishLoop = Task.Run(PublishLoop);
    }

    public void Update(string? description = null, int? stage = null, float? stageProgress = null)
    {
        lock (_lock)
        {
            if (_current.Status != ActivityStatus.Running) return;

            var newStage = Math.Clamp(stage ?? _current.Stage, 1, _current.StageWeights.Count);
            var newProgress = ClampProgress(stageProgress)
                              ?? (newStage == _current.Stage ? _current.StageProgress : null);

            Push(_current with
            {
                Description = description ?? _current.Description,
                Stage = newStage,
                StageProgress = newProgress,
            });
        }
    }

    public void Success(string finalDescription) => Finish(ActivityStatus.Succeeded, finalDescription);

    public void Failed(string failureReason) => Finish(ActivityStatus.Failed, failureReason);

    public async ValueTask DisposeAsync()
    {
        Failed("Stopped unexpectedly");

        await _publishLoop;
    }

    private void Finish(ActivityStatus status, string description)
    {
        lock (_lock)
        {
            if (_current.Status != ActivityStatus.Running) return;

            Push(_current with
            {
                Status = status,
                Description = description,
                FinishedUtc = DateTime.UtcNow,
            });

            _pending.Writer.Complete();
            _onFinished(_current);
        }

        // The final state does not wait for the interval
        _finished.Cancel();
    }

    private void Push(ActivityDto next)
    {
        _current = next with { Revision = _current.Revision + 1 };
        _pending.Writer.TryWrite(_current);
    }

    private async Task PublishLoop()
    {
        await foreach (var update in _pending.Reader.ReadAllAsync())
        {
            await _publish(update);
            await Task.Delay(UpdateInterval, _finished.Token)
                .ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    private static float? ClampProgress(float? progress)
    {
        return progress is { } value && float.IsFinite(value) ? Math.Clamp(value, 0f, 1f) : null;
    }
}
