using System;
using System.Threading;
using System.Threading.Tasks;
using AutoMapper;
using Microsoft.Extensions.Logging;
using Mnema.API.Auth;
using Mnema.API.Connections;
using Mnema.API.Content.Downloads;
using Mnema.API.Content.Releases;
using Mnema.API.Content.Scanning;
using Mnema.API.Data;
using Mnema.API.Metadata;
using Mnema.API.Monitoring;
using Mnema.API.Notifications;
using Mnema.API.Pages;
using Mnema.API.Settings;
using Mnema.Database.Repositories;

namespace Mnema.Database;

public class UnitOfWork(ILogger<UnitOfWork> logger, MnemaDataContext ctx, IMapper mapper) : IUnitOfWork
{
    public IPagesRepository PagesRepository { get; } = new PagesRepository(ctx, mapper);
    public ISettingsRepository SettingsRepository { get; } = new SettingsRepository(ctx);
    public INotificationRepository NotificationRepository { get; } = new NotificationRepository(ctx, mapper);
    public IConnectionRepository ConnectionRepository { get; } = new ConnectionRepository(ctx, mapper);
    public IAcquiredReleaseRepository AcquiredReleaseRepository { get; } = new AcquiredReleaseRepository(ctx, mapper);
    public IChapterPurchaseRepository ChapterPurchaseRepository { get; } = new ChapterPurchaseRepository(ctx, mapper);
    public IReleaseProfileRepository ReleaseProfileRepository { get; } = new ReleaseProfileRepository(ctx, mapper);
    public IIntegrationRepository IntegrationRepository { get; } = new IntegrationRepository(ctx, mapper);
    public IMonitoredSeriesRepository MonitoredSeriesRepository { get; } = new MonitoredSeriesRepository(ctx, mapper);
    public IAuthKeyRepository AuthKeyRepository { get; } = new AuthKeyRepository(ctx, mapper);
    public IProviderSettingsRepository ProviderSettingsRepository { get; } = new ProviderSettingsRepository(ctx, mapper);
    public IExternalDownloadRepository ExternalDownloadRepository { get; } = new ExternalDownloadRepository(ctx, mapper);
    public IMetadataProviderSettingsRepository MetadataProviderSettingsRepository { get; } = new MetadataProviderSettingsRepository(ctx, mapper);
    public IImportRunRepository ImportRunRepository { get; } = new ImportRunRepository(ctx, mapper);
    public IDroppedContentRepository DroppedContentRepository { get; } = new DroppedContentRepository(ctx);

    public async Task<bool> CommitAsync(CancellationToken cancellationToken = default)
    {
        return await ctx.SaveChangesAsync(cancellationToken) > 0;
    }

    public bool HasChanges()
    {
        return ctx.ChangeTracker.HasChanges();
    }

    public async Task<bool> RollbackAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            await ctx.Database.RollbackTransactionAsync(cancellationToken);
        }
        catch (Exception e)
        {
            logger.LogError(e, "An error occured during rollback");
        }

        return true;
    }
}
