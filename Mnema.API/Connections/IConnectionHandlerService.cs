using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Mnema.Common.Localization;
using Mnema.Models.DTOs.Content;
using Mnema.Models.DTOs.UI;
using Mnema.Models.Entities;
using Mnema.Models.Entities.Content;
using Mnema.Models.Enums;

namespace Mnema.API.Connections;

public interface IConnectionHandlerService
{
    List<ConnectionEvent> SupportedEvents { get; }

    Task CommunicateDownloadStarted(Connection connection, DownloadInfo info);
    Task CommunicateDownloadFinished(Connection connection, DownloadInfo info);
    Task CommunicateDownloadFailure(Connection connection, DownloadInfo info, Exception ex);
    Task CommunicateSubscriptionExhausted(Connection connection, DownloadInfo info);
    Task CommunicateDownloadInfo(Connection connection, DownloadInfo info, LocalizedText title, LocalizedText description);
    Task CommunicateSeriesMonitored(Connection connection, MonitoredSeries series);
    Task CommunicateSeriesUnmonitored(Connection connection, MonitoredSeries series);
    Task CommunicateTooManyForAutomatedDownload(Connection connection, MonitoredSeries info, int amount);
    Task CommunicateIntegrationEvent(Connection connection, Integration client);
    Task CommunicateException(Connection connection, string message, Exception ex);
    Task CommunicateProviderEnabledSwitch(Connection connection, Provider provider);
    Task CommunicateChaptersPurchased(Connection connection, ChapterPurchaseInfo info);
    Task CommunicateChaptersNotPurchased(Connection connection, ChapterPurchaseInfo info);

    /// <summary>
    ///     Returns the form for configuration this specific external service
    /// </summary>
    /// <param name="cancellationToken"></param>
    /// <returns></returns>
    /// <remarks>Throws <see cref="NotImplementedException" /> when called on a non-keyed implementation</remarks>
    Task<List<FormFieldDefinition>> GetConfigurationFormControls(CancellationToken cancellationToken);
}
