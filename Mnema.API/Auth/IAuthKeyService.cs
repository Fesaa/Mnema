using System.Collections.Generic;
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
    List<FormFieldDefinition> GetAuthKeyForm(ClaimsPrincipal principal);
}
