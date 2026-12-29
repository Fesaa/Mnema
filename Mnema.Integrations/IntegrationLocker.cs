using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Mnema.API.Connections;

namespace Mnema.Integrations;

internal static class IntegrationLocker
{
    public static Func<string, Task> For(IServiceScopeFactory scopeFactory, Guid integrationId)
    {
        return async message =>
        {
            using var scope = scopeFactory.CreateScope();
            var integrationService = scope.ServiceProvider.GetRequiredService<IIntegrationService>();
            await integrationService.MarkAsFailed(integrationId, message, CancellationToken.None);
        };
    }
}
