using System.Threading;
using System.Threading.Tasks;

namespace Mnema.API.Scheduling;

public interface IScheduled
{
    Task EnsureScheduledAsync(CancellationToken cancellationToken);
}
