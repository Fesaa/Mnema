using System;
using System.Threading;
using System.Threading.Tasks;
using Mnema.API.Data;
using Mnema.Models.Entities.Content;

namespace Mnema.API.Content.Downloads;

public interface IDroppedContentRepository : IDbOnlyEntityRepository<DroppedContent>
{
    Task<bool> ExistsByMonitoredSeriesIdAsync(Guid monitoredSeriesId, CancellationToken cancellationToken);
    Task<DroppedContent?> GetByMonitoredSeriesIdAsync(Guid monitoredSeriesId, CancellationToken cancellationToken);
}
