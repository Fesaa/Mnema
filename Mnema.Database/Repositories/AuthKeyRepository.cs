using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AutoMapper;
using Microsoft.EntityFrameworkCore;
using Mnema.API.Auth;
using Mnema.Models.DTOs;
using Mnema.Models.Entities.Authentication;

namespace Mnema.Database.Repositories;

public class AuthKeyRepository(MnemaDataContext ctx, IMapper mapper) : AbstractEntityRepository<AuthKey, AuthKeyDto>(ctx, mapper), IAuthKeyRepository
{

    public async Task<AuthKey?> GetAuthKey(string key, CancellationToken cancellationToken)
    {
        var expected = Encoding.UTF8.GetBytes(key);
        var keys = await Ctx.AuthKeys.AsNoTracking().ToListAsync(cancellationToken);

        return keys.FirstOrDefault(k => CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(k.Key), expected));
    }

    public Task<AuthKey?> GetAuthKeyWithRoles(List<string> roles, CancellationToken cancellationToken)
    {
        return Ctx.AuthKeys
            .Where(k => roles.All(r => k.Roles.Contains(r)))
            .OrderByDescending(k => k.CreatedUtc)
            .FirstOrDefaultAsync(cancellationToken);
    }
}
