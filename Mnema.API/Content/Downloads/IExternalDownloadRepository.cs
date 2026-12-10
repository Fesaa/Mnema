using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Mnema.API.Data;
using Mnema.Models.DTOs.Content;
using Mnema.Models.Entities.Content;

namespace Mnema.API.Content.Downloads;

public interface IExternalDownloadRepository : IEntityRepository<ExternalDownload, ExternalDownloadDto>
{
    Task<List<ExternalDownload>> GetByExternalId(string externalId, CancellationToken ct = default);
    Task<Dictionary<string, List<ExternalDownload>>> GetByExternalIds(IEnumerable<string> ids, CancellationToken ct = default);
    Task<bool> ExistsByExternalId(string externalId, CancellationToken ct = default);

    Task DeleteByExternalId(string externalId, CancellationToken ct = default);
}
