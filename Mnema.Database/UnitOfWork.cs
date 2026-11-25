using System;
using System.Threading;
using System.Threading.Tasks;
using AutoMapper;
using Microsoft.Extensions.Logging;
using Mnema.API;
using Mnema.API.Content;
using Mnema.API.Repositories;
using Mnema.Database.Repositories;

namespace Mnema.Database;

public class UnitOfWork(ILogger<UnitOfWork> logger, MnemaDataContext ctx, IMapper mapper) : IUnitOfWork
{
    public IPagesRepository PagesRepository { get; } = new PagesRepository(ctx, mapper);
    public ISettingsRepository SettingsRepository { get; } = new SettingsRepository(ctx);
    public INotificationRepository NotificationRepository { get; } = new NotificationRepository(ctx, mapper);
    public IConnectionRepository ConnectionRepository { get; } = new ConnectionRepository(ctx, mapper);
    public IContentReleaseRepository ContentReleaseRepository { get; } = new ContentReleaseRepository(ctx, mapper);
    public IDownloadClientRepository DownloadClientRepository { get; } = new DownloadClientRepository(ctx, mapper);
    public IContentReleaseRepository ImportedReleaseRepository { get; } = new ImportedContentReleaseRepository(ctx, mapper);
    public IMonitoredSeriesRepository MonitoredSeriesRepository { get; } = new MonitoredSeriesRepository(ctx, mapper);
    public IAuthKeyRepository AuthKeyRepository { get; } = new AuthKeyRepository(ctx, mapper);
    public IProviderSettingsRepository ProviderSettingsRepository { get; } = new ProviderSettingsRepository(ctx, mapper);
    public IExternalDownloadRepository ExternalDownloadRepository { get; } = new ExternalDownloadRepository(ctx, mapper);
    public IMetadataProviderSettingsRepository MetadataProviderSettingsRepository { get; } = new MetadataProviderSettingsRepository(ctx, mapper);
    public IImportScanRepository ImportScanRepository { get; } = new ImportScanRepository(ctx, mapper);
    public IDroppedContentRepository DroppedContentRepository { get; } = new DroppedContentRepository(ctx);
    public IReleaseFilterRuleRepository ReleaseFilterRuleRepository { get; } = new ReleaseFilterRuleRepository(ctx, mapper);
    public IReleaseDecisionRepository ReleaseDecisionRepository { get; } = new ReleaseDecisionRepository(ctx, mapper);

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
