using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Mnema.API.Auth;
using Mnema.API.Data;
using Mnema.Common.Exceptions;
using Mnema.Models.DTOs;
using Mnema.Models.DTOs.UI;
using Mnema.Models.Entities.Authentication;
using Mnema.Models.GenericForms;

namespace Mnema.Services;

public partial class AuthKeyService(IUnitOfWork unitOfWork): IAuthKeyService
{

    private static readonly Regex AuthKeyRegex = MyRegex();

    public async Task CreateAuthKey(AuthKeyDto dto, CancellationToken cancellationToken)
    {
        if (!AuthKeyRegex.IsMatch(dto.Key))
            throw new BadRequestException("errors.invalid-auth-key");

        var authkey = new AuthKey
        {
            Name = dto.Name,
            Roles = dto.Roles.ToList(),
            Key = dto.Key
        };

        unitOfWork.AuthKeyRepository.Add(authkey);
        await unitOfWork.CommitAsync(cancellationToken);
    }

    public async Task UpdateAuthKey(AuthKeyDto dto, CancellationToken cancellationToken)
    {
        var authKey = await unitOfWork.AuthKeyRepository.GetById(dto.Id, cancellationToken);
        if (authKey == null) throw new NotFoundException();

        if (!MyRegex().IsMatch(dto.Key))
            throw new BadRequestException("errors.invalid-auth-key");

        authKey.Key = dto.Key;
        authKey.Name = dto.Name;
        authKey.Roles = dto.Roles.ToList();

        unitOfWork.AuthKeyRepository.Update(authKey);
        await unitOfWork.CommitAsync(cancellationToken);
    }

    public FormDefinition GetAuthKeyForm(ClaimsPrincipal principal)
    {
        var roles = principal.Claims
            .Where(c => c.Type == ClaimTypes.Role)
            .Select(c => SelectOption<string>.FromString(c.Value));

        return FormGenerator.For<AuthKeyDto>()
            .Options(k => k.Roles, roles)
            .Build();
    }

    [GeneratedRegex(AuthKeyDto.KeyPattern)]
    private static partial Regex MyRegex();
}
