using System.Threading;
using System.Threading.Tasks;
using Mnema.API.Auth;
using Mnema.API.Connections;
using Mnema.API.Content.Downloads;
using Mnema.API.Content.Releases;
using Mnema.API.Content.Scanning;
using Mnema.API.Metadata;
using Mnema.API.Monitoring;
using Mnema.API.Notifications;
using Mnema.API.Pages;
using Mnema.API.Settings;

namespace Mnema.API.Data;

public interface IUnitOfWork
{
    IPagesRepository PagesRepository { get; }
    ISettingsRepository SettingsRepository { get; }
    INotificationRepository NotificationRepository { get; }
    IConnectionRepository ConnectionRepository { get; }
    IAcquiredReleaseRepository AcquiredReleaseRepository { get; }
    IChapterPurchaseRepository ChapterPurchaseRepository { get; }
    IReleaseProfileRepository ReleaseProfileRepository { get; }
    IIntegrationRepository IntegrationRepository { get; }
    IMonitoredSeriesRepository MonitoredSeriesRepository { get; }
    IAuthKeyRepository AuthKeyRepository { get; }
    IProviderSettingsRepository ProviderSettingsRepository { get; }
    IExternalDownloadRepository ExternalDownloadRepository { get; }
    IMetadataProviderSettingsRepository MetadataProviderSettingsRepository { get; }
    IImportRunRepository ImportRunRepository { get; }
    IDroppedContentRepository DroppedContentRepository { get; }

    Task<bool> CommitAsync(CancellationToken cancellationToken = default);
    bool HasChanges();
    Task<bool> RollbackAsync(CancellationToken cancellationToken = default);
}
