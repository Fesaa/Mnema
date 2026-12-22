using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Mnema.Models.DTOs.Content;

namespace Mnema.API.Content.Releases;

public interface IReleaseProfileService
{
    Task<Guid> Save(ReleaseProfileDto dto, CancellationToken cancellationToken = default);
    ReleaseProfileTestResultDto Test(TestReleaseProfileDto dto);
    Task<List<string>> GetKnownGroups(CancellationToken cancellationToken = default);
}
