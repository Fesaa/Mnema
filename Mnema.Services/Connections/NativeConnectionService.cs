using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using AutoMapper;
using Mnema.API.Data;
using Mnema.API.Notifications;
using Mnema.Common.Extensions;
using Mnema.Models.DTOs;
using Mnema.Models.DTOs.Content;
using Mnema.Models.DTOs.UI;
using Mnema.Models.Entities;
using Mnema.Models.Entities.Content;

namespace Mnema.Services.Connections;

internal class NativeConnectionService(
    IUnitOfWork unitOfWork,
    IMessageService messageService,
    IMapper mapper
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

    public override Task CommunicateDownloadStarted(Connection connection, DownloadInfo info)
    {
        return SendNotification(new Notification
        {
            Title = "Download Started",
            Summary = $"Download for {info.Name} has started.",
            Body = info.Description,
            Colour = NotificationColour.Primary,
        });
    }

    public override Task CommunicateDownloadFinished(Connection connection, DownloadInfo info)
    {
        if (info.Problems != null)
        {
            return SendNotification(new Notification
            {
                Title = "Download finished with problems",
                Summary = $"Some chapters of {info.Name} could not be downloaded.",
                Body = info.Problems.ToMessage().Limit(MaxBodyLength),
                Colour = NotificationColour.Warning,
            });
        }

        return SendNotification(new Notification
        {
            Title = "Download Finished",
            Summary = $"Download for {info.Name} has finished.",
            Body = info.Description,
            Colour = NotificationColour.Primary,
        });
    }

    public override Task CommunicateDownloadFailure(Connection connection, DownloadInfo info, Exception ex)
    {
        return SendNotification(new Notification
        {
            Title = "Download Failed",
            Summary = $"Download for {info.Name} has failed.",
            Body = ex.Message.Limit(MaxBodyLength),
            Colour = NotificationColour.Error,
        });
    }

    public override Task CommunicateSubscriptionExhausted(Connection connection, DownloadInfo info)
    {
        return SendNotification(new Notification
        {
            Title = "Subscription Completed",
            Summary = $"The subscription for {info.Name} has downloaded everything.",
            Body = info.Description,
            Colour = NotificationColour.Primary,
        });
    }

    public override Task CommunicateTooManyForAutomatedDownload(Connection connection, MonitoredSeries info, int amount)
    {
        return SendNotification(new Notification()
        {
            Title = "Manual intervention required",
            Summary = $"Cannot automatically start download for {info.Title} as it wants to download {amount} chapters at once.",
            Body = string.Empty,
            Colour = NotificationColour.Warning,
        });
    }

    public override async Task CommunicateIntegrationEvent(Connection connection, Integration client)
    {
        await SendNotification(new Notification
        {
            Title = client.IsFailed ? "Integration locked" : "Integration unlocked",
            Summary = client.IsFailed
                ? $"Client {client.Name} is unreachable and is locked until {client.FailedAt?.AddHours(1)}"
                : $"Client {client.Name} is reachable again and has been unlocked",
            Body = string.Empty,
            Colour = client.IsFailed ? NotificationColour.Warning : NotificationColour.Primary,
        });
    }

    public override Task CommunicateChaptersPurchased(Connection connection, ChapterPurchaseInfo info)
    {
        return SendNotification(new Notification
        {
            Title = "Chapters bought",
            Summary = $"Bought {info.Chapters.Count} new chapter(s) of {info.SeriesTitle}.",
            Body = info.ToMessage().Limit(MaxBodyLength),
            Colour = NotificationColour.Primary,
        });
    }

    public override Task CommunicateChaptersNotPurchased(Connection connection, ChapterPurchaseInfo info)
    {
        return SendNotification(new Notification
        {
            Title = "New chapters to buy",
            Summary = $"{info.Chapters.Count} new chapter(s) of {info.SeriesTitle} were not bought automatically.",
            Body = info.ToMessage().Limit(MaxBodyLength),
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
