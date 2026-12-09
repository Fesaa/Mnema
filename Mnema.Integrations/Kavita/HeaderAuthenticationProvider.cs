using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Kiota.Abstractions;
using Microsoft.Kiota.Abstractions.Authentication;

namespace Mnema.Integrations.Kavita;

internal sealed class HeaderAuthenticationProvider(string headerName, string apiKey) : IAuthenticationProvider
{
    public Task AuthenticateRequestAsync(RequestInformation request,
        Dictionary<string, object>? additionalAuthenticationContext = null, CancellationToken cancellationToken = default)
    {
        request.Headers.Add(headerName, apiKey);
        return Task.CompletedTask;
    }
}
