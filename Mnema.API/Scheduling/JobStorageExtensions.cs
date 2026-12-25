using System;
using System.Linq.Expressions;
using System.Threading.Tasks;
using Hangfire;
using Hangfire.Common;
using Hangfire.Storage;

namespace Mnema.API.Scheduling;

public static class JobStorageExtensions
{
    public static bool IsQueuedOrRunning<T>(this JobStorage storage, Expression<Func<T, Task>> call, string? queue = null)
    {
        queue ??= HangfireQueue.Default;

        var wanted = InvocationData.SerializeJob(Job.FromExpression(call));
        var monitoring = storage.GetMonitoringApi();

        return monitoring.EnqueuedJobs(queue, 0, int.MaxValue).Exists(j => IsSameCall(j.Value?.Job))
            || monitoring.ProcessingJobs(0, int.MaxValue).Exists(j => IsSameCall(j.Value?.Job));

        bool IsSameCall(Job? job)
        {
            if (job == null) return false;

            var data = InvocationData.SerializeJob(job);
            return data.Type == wanted.Type && data.Method == wanted.Method && data.Arguments == wanted.Arguments;
        }
    }
}
