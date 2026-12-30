using System;
using System.Threading;
using System.Threading.Tasks;
using Mnema.Common.Localization;
using Mnema.Models.DTOs;
using Mnema.Models.DTOs.Content;
using Mnema.Models.DTOs.UI;
using Mnema.Models.Entities;
using Mnema.Models.Entities.Content;
using Mnema.Models.Enums;

namespace Mnema.API.Connections;

public interface IConnectionService
{
    void CommunicateDownloadStarted(DownloadInfo info);
    void CommunicateDownloadFinished(DownloadInfo info);
    void CommunicateDownloadFailure(DownloadInfo info, Exception ex);
    void CommunicateSeriesExhausted(DownloadInfo info);
    void CommunicateDownloadInfo(DownloadInfo info, LocalizedText title, LocalizedText description);
    Task CommunicateSeriesMonitored(Guid id, CancellationToken cancellationToken = default);
    Task CommunicateSeriesUnmonitored(Guid id, CancellationToken cancellationToken = default);
    void CommunicateTooManyForAutomatedDownload(MonitoredSeries info, int amount);
    void CommunicateIntegrationEvent(Integration client);
    void CommunicateException(string message, Exception ex);
    void CommunicateProviderEnabledSwitch(Provider provider);
    void CommunicateChaptersPurchased(ChapterPurchaseInfo info);
    void CommunicateChaptersNotPurchased(ChapterPurchaseInfo info);

    Task UpdateConnection(ConnectionDto connection, CancellationToken cancellationToken);
    Task<FormDefinition> GetForm(ConnectionType type, CancellationToken cancellationToken);
}
