using System;
using System.Threading;
using System.Threading.Tasks;
using Mnema.Models.DTOs.Content;

namespace Mnema.API.Content.Releases;

public interface IUpgradeService
{
    Task<bool> MayReplace(Guid acquiredReleaseId, string sourcePath, string libraryPath, CancellationToken cancellationToken = default);
    Task AssignOrigin(Guid monitoredSeriesId, AssignOriginDto dto, CancellationToken cancellationToken = default);
}
