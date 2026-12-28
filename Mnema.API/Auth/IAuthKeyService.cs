using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Mnema.Models.DTOs;
using Mnema.Models.DTOs.UI;

namespace Mnema.API.Auth;

public interface IAuthKeyService
{
    Task CreateAuthKey(AuthKeyDto dto, CancellationToken cancellationToken);
    Task UpdateAuthKey(AuthKeyDto dto, CancellationToken cancellationToken);
    FormDefinition GetAuthKeyForm(ClaimsPrincipal principal);
}
