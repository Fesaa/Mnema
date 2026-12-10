using System.Collections.Generic;
using System.Threading.Tasks;
using Mnema.Models.DTOs.Content;
using Mnema.Models.Enums;

namespace Mnema.API.Content.Downloads;

public interface IDownloadService
{
    Task StartDownload(DownloadRequestDto request);

    Task CancelDownload(StopRequestDto request);

    Task<IList<DownloadInfo>> GetCurrentContent();

    Task<bool> HasContent(Provider provider, string id);
}
