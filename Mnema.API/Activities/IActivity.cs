using System;

namespace Mnema.API.Activities;

public interface IActivity : IAsyncDisposable
{
    void Update(string? description = null, int? stage = null, float? stageProgress = null);

    void Success(string finalDescription);
    void Failed(string failureReason);
}
