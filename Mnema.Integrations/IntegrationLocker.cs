using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Mnema.API.Connections;

namespace Mnema.Integrations;

internal static class IntegrationLocker
{
    public static Func<Task> For(IServiceScopeFactory scopeFactory, Guid integrationId)
    {
        return async () =>
        {
            using var scope = scopeFactory.CreateScope();
            var integrationService = scope.ServiceProvider.GetRequiredService<IIntegrationService>();
            await integrationService.MarkAsFailed(integrationId, CancellationToken.None);
        };
    }
}
