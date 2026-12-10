using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Mnema.API.Data;
using Mnema.Models.DTOs;
using Mnema.Models.Entities.Authentication;

namespace Mnema.API.Auth;

public interface IAuthKeyRepository : IEntityRepository<AuthKey, AuthKeyDto>
{
    public Task<AuthKey?> GetAuthKey(string key, CancellationToken cancellationToken);
    public Task<AuthKey?> GetAuthKeyWithRoles(List<string> roles, CancellationToken cancellationToken);
}
