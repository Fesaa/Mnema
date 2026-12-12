using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Mnema.API.Data;
using Mnema.API.Scheduling;

namespace Mnema.Server;

public class JobsBootstrapper(IServiceScopeFactory scopeFactory) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();

        // Scans run in this process, so any that are unfinished at startup were interrupted and will never complete
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        await unitOfWork.ImportScanRepository.FailUnfinishedScans(cancellationToken);

        var schedulers = scope.ServiceProvider.GetServices<IScheduled>();

        foreach (var scheduler in schedulers)
        {
            await scheduler.EnsureScheduledAsync(cancellationToken);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }
}
