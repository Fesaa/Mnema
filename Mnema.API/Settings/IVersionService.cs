using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Mnema.Models.DTOs.External;

namespace Mnema.API.Settings;

public interface IVersionService
{
    Task<IEnumerable<ReleaseInfoDto>> GetReleaseInfosAsync(CancellationToken cancellationToken);
    Task SyncDbVersions(CancellationToken cancellationToken);
}
