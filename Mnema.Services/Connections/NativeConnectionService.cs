using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using AutoMapper;
using Mnema.API.Data;
using Mnema.API.Localization;
using Mnema.API.Notifications;
using Mnema.Common.Extensions;
using Mnema.Models.DTOs;
using Mnema.Models.DTOs.Content;
using Mnema.Models.DTOs.UI;
using Mnema.Models.Entities;
using Mnema.Models.Entities.Content;
using Mnema.Services.Localization;

namespace Mnema.Services.Connections;

internal class NativeConnectionService(
    IUnitOfWork unitOfWork,
    IMessageService messageService,
    IMapper mapper,
    ILocalizationService localizationService
) : AbstractConnectionHandlerService
{
    private const int MaxSummaryLength = 512;
    private const int MaxBodyLength = 4096;

    public override List<ConnectionEvent> SupportedEvents { get; } =
    [
        ConnectionEvent.DownloadStarted,
        ConnectionEvent.DownloadFinished,
        ConnectionEvent.DownloadFailure,
        ConnectionEvent.SubscriptionExhausted,
        ConnectionEvent.TooManyForAutomatedDownload,
        ConnectionEvent.IntegrationEvents,
        ConnectionEvent.ChaptersPurchased,
        ConnectionEvent.ChaptersNotPurchased,
    ];

    public override async Task CommunicateDownloadStarted(Connection connection, DownloadInfo info)
    {
        var localizer = await localizationService.GetLocalizerAsync();

        await SendNotification(new Notification
        {
            Title = localizer["notifications.download-started.title"],
            Summary = localizer["notifications.download-started.summary", info.Name],
            Body = info.Description,
            Colour = NotificationColour.Primary,
        });
    }

    public override async Task CommunicateDownloadFinished(Connection connection, DownloadInfo info)
    {
        var localizer = await localizationService.GetLocalizerAsync();

        if (info.Problems != null)
        {
            await SendNotification(new Notification
            {
                Title = localizer["notifications.download-problems.title"],
                Summary = localizer["notifications.download-problems.summary", info.Name],
                Body = info.Problems.ToMessage(localizer).Limit(MaxBodyLength),
                Colour = NotificationColour.Warning,
            });
            return;
        }

        await SendNotification(new Notification
        {
            Title = localizer["notifications.download-finished.title"],
            Summary = localizer["notifications.download-finished.summary", info.Name],
            Body = info.Description,
            Colour = NotificationColour.Primary,
        });
    }

    public override async Task CommunicateDownloadFailure(Connection connection, DownloadInfo info, Exception ex)
    {
        var localizer = await localizationService.GetLocalizerAsync();

        await SendNotification(new Notification
        {
            Title = localizer["notifications.download-failed.title"],
            Summary = localizer["notifications.download-failed.summary", info.Name],
            Body = ex.Message.Limit(MaxBodyLength),
            Colour = NotificationColour.Error,
        });
    }

    public override async Task CommunicateSubscriptionExhausted(Connection connection, DownloadInfo info)
    {
        var localizer = await localizationService.GetLocalizerAsync();

        await SendNotification(new Notification
        {
            Title = localizer["notifications.subscription-exhausted.title"],
            Summary = localizer["notifications.subscription-exhausted.summary", info.Name],
            Body = info.Description,
            Colour = NotificationColour.Primary,
        });
    }

    public override async Task CommunicateTooManyForAutomatedDownload(Connection connection, MonitoredSeries info, int amount)
    {
        var localizer = await localizationService.GetLocalizerAsync();

        await SendNotification(new Notification()
        {
            Title = localizer["notifications.too-many-chapters.title"],
            Summary = localizer["notifications.too-many-chapters.summary", info.Title, amount],
            Body = string.Empty,
            Colour = NotificationColour.Warning,
        });
    }

    public override async Task CommunicateIntegrationEvent(Connection connection, Integration client)
    {
        var localizer = await localizationService.GetLocalizerAsync();

        await SendNotification(new Notification
        {
            Title = client.IsFailed ? localizer["notifications.integration-locked.title"] : localizer["notifications.integration-unlocked.title"],
            Summary = client.IsFailed
                ? localizer["notifications.integration-locked.summary", client.Name, client.FailedAt?.AddHours(1)!]
                : localizer["notifications.integration-unlocked.summary", client.Name],
            Body = string.Empty,
            Colour = client.IsFailed ? NotificationColour.Warning : NotificationColour.Primary,
        });
    }

    public override async Task CommunicateChaptersPurchased(Connection connection, ChapterPurchaseInfo info)
    {
        var localizer = await localizationService.GetLocalizerAsync();

        await SendNotification(new Notification
        {
            Title = localizer["notifications.chapters-bought.title"],
            Summary = localizer["notifications.chapters-bought.summary", info.Chapters.Count, info.SeriesTitle],
            Body = info.ToMessage(localizer).Limit(MaxBodyLength),
            Colour = NotificationColour.Primary,
        });
    }

    public override async Task CommunicateChaptersNotPurchased(Connection connection, ChapterPurchaseInfo info)
    {
        var localizer = await localizationService.GetLocalizerAsync();

        await SendNotification(new Notification
        {
            Title = localizer["notifications.chapters-not-bought.title"],
            Summary = localizer["notifications.chapters-not-bought.summary", info.Chapters.Count, info.SeriesTitle],
            Body = info.ToMessage(localizer).Limit(MaxBodyLength),
            Colour = NotificationColour.Warning,
        });
    }

    public override Task<List<FormFieldDefinition>> GetConfigurationFormControls(CancellationToken cancellationToken)
    {
        return Task.FromResult(new List<FormFieldDefinition>());
    }

    private async Task SendNotification(Notification notification)
    {
        unitOfWork.NotificationRepository.AddNotification(notification);
        await unitOfWork.CommitAsync();

        await messageService.NotificationAdded(1);

        var dto = mapper.Map<NotificationDto>(notification);
        await messageService.Notify(dto);
    }
}
