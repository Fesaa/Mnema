using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AutoMapper;
using Microsoft.EntityFrameworkCore;
using Mnema.API.Content.Downloads;
using Mnema.Models.DTOs.Content;
using Mnema.Models.Entities.Content;

namespace Mnema.Database.Repositories;

public class ExternalDownloadRepository(MnemaDataContext ctx, IMapper mapper)
    : AbstractEntityRepository<ExternalDownload, ExternalDownloadDto>(ctx, mapper), IExternalDownloadRepository
{
    public Task<List<ExternalDownload>> GetByExternalId(string externalId, CancellationToken ct = default)
    {
        return Ctx.ExternalDownloads
            .Where(d => d.ExternalId == externalId)
            .ToListAsync(ct);;
    }

    public Task<Dictionary<string, List<ExternalDownload>>> GetByExternalIds(IEnumerable<string> ids,
        CancellationToken ct = default)
    {
        return Ctx.ExternalDownloads
            .Where(d => ids.Contains(d.ExternalId))
            .GroupBy(d => d.ExternalId)
            .ToDictionaryAsync(g => g.Key, g => g.ToList(), ct);
    }

    public Task<bool> ExistsByExternalId(string externalId, CancellationToken ct = default)
    {
        return Ctx.ExternalDownloads.AnyAsync(d => d.ExternalId == externalId, ct);
    }

    public Task DeleteByExternalId(string externalId, CancellationToken ct = default)
    {
        return Ctx.ExternalDownloads
            .Where(d => d.ExternalId == externalId)
            .ExecuteDeleteAsync(ct);
    }
}
