using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Mnema.Models.DTOs.Content;
using Mnema.Models.Publication;

namespace Mnema.API.Content.Covers;

public interface ICoverRepository
{
    Task<List<Cover>> GetCovers(DownloadRequestDto request, CancellationToken cancellationToken);
}
