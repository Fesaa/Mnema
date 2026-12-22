using System;
using System.Threading;
using System.Threading.Tasks;
using Mnema.API.Data;
using Mnema.Models.DTOs.Content;
using Mnema.Models.Entities.Content;

namespace Mnema.API.Content.Releases;

public interface IReleaseProfileRepository: IEntityRepository<ReleaseProfile, ReleaseProfileDto>
{
    Task<ReleaseProfile?> GetForSeries(Guid? monitoredSeriesId, CancellationToken cancellationToken = default);
    Task ClearDefault(Guid exceptId, CancellationToken cancellationToken = default);
}
