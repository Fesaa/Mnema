using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Discord;
using Discord.Webhook;
using Microsoft.Extensions.Logging;
using Mnema.API.Data;
using Mnema.API.Settings;
using Mnema.Common;
using Mnema.Common.Extensions;
using Mnema.Models.DTOs.Content;
using Mnema.Models.DTOs.UI;
using Mnema.Models.Entities;
using Mnema.Models.Entities.Content;
using Mnema.Models.Enums;
using Mnema.Models.Internal;

namespace Mnema.Services.Connections;

internal class DiscordConnectionService(
    ILogger<DiscordConnectionService> logger,
    HttpClient httpClient,
    IUnitOfWork unitOfWork,
    ISettingsService settingsService
) : AbstractConnectionHandlerService
{
    private static readonly IMetadataKey<string?> WebhookKey = MetadataKeys.OptionalString("webhook");
    private static readonly IMetadataKey<string?> UsernameKey = MetadataKeys.OptionalString("username");
    private static readonly IMetadataKey<string?> AvatarKey = MetadataKeys.OptionalString("avatar");

    private const int MaxDescriptionLength = 4096;
    private const int MaxPurchasesShown = 10;

    public override List<ConnectionEvent> SupportedEvents { get; } =
    [
        ConnectionEvent.DownloadStarted,
        ConnectionEvent.DownloadFinished,
        ConnectionEvent.DownloadFailure,
        ConnectionEvent.SubscriptionExhausted,
        ConnectionEvent.SeriesMonitored,
        ConnectionEvent.SeriesUnmonitored,
        ConnectionEvent.TooManyForAutomatedDownload,
        ConnectionEvent.IntegrationEvents,
        ConnectionEvent.Exception,
        ConnectionEvent.GenericDownloadInfo,
        ConnectionEvent.ProviderSettingEvents,
        ConnectionEvent.ChaptersPurchased,
        ConnectionEvent.ChaptersNotPurchased,
    ];

    public override async Task CommunicateDownloadStarted(Connection connection, DownloadInfo info)
    {
        var embed = new EmbedBuilder()
            .WithTitle("Download Started")
            .WithDescription($"**{info.Name}**\n\n{info.Description}".Limit(MaxDescriptionLength))
            .WithColor(Color.Blue) // Blue
            .WithTimestamp(DateTime.UtcNow)
            .WithFields(BuildDefaultEmbedFields(info))
            .WithFooter(new EmbedFooterBuilder().WithText($"ID: {info.Id}"));

        if (!string.IsNullOrEmpty(info.RefUrl))
            embed.WithUrl(info.RefUrl);

        if (!string.IsNullOrEmpty(info.ImageUrl))
            embed.WithImageUrl(info.ImageUrl);

        await SendMessage(connection, [embed.Build()], await MonitoredSeriesComponents(info.MonitoredSeriesId));
    }

    public override async Task CommunicateDownloadFinished(Connection connection, DownloadInfo info)
    {
        var embed = new EmbedBuilder()
            .WithTitle(info.Problems == null ? "Download Complete" : "Download finished with problems")
            .WithDescription($"**{info.Name}**\n\n{info.Problems?.ToMessage() ?? info.Description}".Limit(MaxDescriptionLength))
            .WithColor(info.Problems == null ? Color.Green : Color.Orange)
            .WithTimestamp(DateTime.UtcNow)
            .WithFields(BuildDefaultEmbedFields(info))
            .WithFooter(new EmbedFooterBuilder().WithText($"ID: {info.Id}"));

        if (!string.IsNullOrEmpty(info.RefUrl))
            embed.WithUrl(info.RefUrl);

        if (!string.IsNullOrEmpty(info.ImageUrl))
            embed.WithImageUrl(info.ImageUrl);

        await SendMessage(connection, [embed.Build()], await MonitoredSeriesComponents(info.MonitoredSeriesId));
    }

    public override async Task CommunicateSubscriptionExhausted(Connection connection, DownloadInfo info)
    {
        var embed = new EmbedBuilder()
            .WithTitle("Series fully downloaded")
            .WithDescription($"**{info.Name}**\n\n{info.Description}".Limit(MaxDescriptionLength))
            .WithColor(Color.Gold)
            .WithTimestamp(DateTime.UtcNow)
            .WithFields(BuildDefaultEmbedFields(info))
            .WithFooter(new EmbedFooterBuilder().WithText($"ID: {info.Id}"));

        if (!string.IsNullOrEmpty(info.RefUrl))
            embed.WithUrl(info.RefUrl);

        if (!string.IsNullOrEmpty(info.ImageUrl))
            embed.WithImageUrl(info.ImageUrl);

        await SendMessage(connection, [embed.Build()], await MonitoredSeriesComponents(info.MonitoredSeriesId));
    }

    public override async Task CommunicateDownloadInfo(Connection connection, DownloadInfo info, string title, string description)
    {
        var embed = new EmbedBuilder()
            .WithTitle(title)
            .WithDescription(description.Limit(MaxDescriptionLength))
            .WithColor(Color.Blue)
            .WithTimestamp(DateTime.UtcNow)
            .WithFields(BuildDefaultEmbedFields(info))
            .WithFooter(new EmbedFooterBuilder().WithText($"ID: {info.Id}"));

        if (!string.IsNullOrEmpty(info.RefUrl))
            embed.WithUrl(info.RefUrl);

        if (!string.IsNullOrEmpty(info.ImageUrl))
            embed.WithImageUrl(info.ImageUrl);

        await SendMessage(connection, [embed.Build()], await MonitoredSeriesComponents(info.MonitoredSeriesId));
    }

    public override async Task CommunicateSeriesMonitored(Connection connection, MonitoredSeries series)
    {
        var embed = new EmbedBuilder()
            .WithTitle("Series monitored")
            .WithDescription($"**{series.Title}**\n\n{series.Summary}".Limit(MaxDescriptionLength))
            .WithColor(Color.DarkGreen)
            .WithTimestamp(DateTime.UtcNow)
            .WithFooter(new EmbedFooterBuilder().WithText($"ID: {series.Id}"));

        if (!string.IsNullOrEmpty(series.RefUrl))
            embed.WithUrl(series.RefUrl);

        if (!string.IsNullOrEmpty(series.CoverUrl) && series.CoverUrl.StartsWith("http"))
            embed.WithImageUrl(series.CoverUrl);

        await SendMessage(connection, [embed.Build()], await MonitoredSeriesComponents(series.Id));
    }

    public override async Task CommunicateSeriesUnmonitored(Connection connection, MonitoredSeries series)
    {
        var embed = new EmbedBuilder()
            .WithTitle("Series unmonitored")
            .WithDescription($"**{series.Title}**\n\n{series.Summary}".Limit(MaxDescriptionLength))
            .WithColor(Color.Red)
            .WithTimestamp(DateTime.UtcNow)
            .WithFooter(new EmbedFooterBuilder().WithText($"ID: {series.Id}"));

        if (!string.IsNullOrEmpty(series.RefUrl))
            embed.WithUrl(series.RefUrl);

        if (!string.IsNullOrEmpty(series.CoverUrl) && series.CoverUrl.StartsWith("http"))
            embed.WithImageUrl(series.CoverUrl);

        await SendMessage(connection, [embed.Build()]);
    }

    public override async Task CommunicateTooManyForAutomatedDownload(Connection connection, MonitoredSeries series, int amount)
    {
        var host = await settingsService.GetSettingAsync(ServerSettingKeys.Host);

        var embed = new EmbedBuilder()
            .WithTitle("Manual intervention required")
            .WithDescription(
                $"Cannot automatically start download for {series.Title} as it wants to download {amount} chapters at once.")
            .WithColor(Color.Orange)
            .WithTimestamp(DateTime.UtcNow)
            .WithFooter(new EmbedFooterBuilder().WithText($"ID: {series.Id}"));

        if (!string.IsNullOrEmpty(series.RefUrl))
            embed.WithUrl(series.RefUrl);

        if (!string.IsNullOrEmpty(series.CoverUrl) && series.CoverUrl.StartsWith("http"))
            embed.WithImageUrl(series.CoverUrl);

        if (string.IsNullOrEmpty(host))
            await SendMessage(connection, [embed.Build()]);

        await SendMessage(connection, [embed.Build()], new ComponentBuilder()
            .WithButton(new ButtonBuilder()
                .WithLabel("Open Downloads")
                .WithUrl($"{host}/active-downloads")
                .WithStyle(ButtonStyle.Link))
            .Build());
    }

    public override async Task CommunicateIntegrationEvent(Connection connection, Integration client)
    {
        var host = await settingsService.GetSettingAsync(ServerSettingKeys.Host);

        var colour = client.IsFailed ? Color.Red : Color.Green;

        var embed = new EmbedBuilder()
            .WithTitle(client.IsFailed ? "Integration locked" : "Integration unlocked")
            .WithDescription(client.IsFailed
                ? $"Client {client.Name} is unreachable and is locked until {client.FailedAt?.AddHours(1)}"
                : $"Client {client.Name} is reachable again and has been unlocked")
            .WithColor(colour)
            .WithTimestamp(DateTime.UtcNow)
            .WithFooter(new EmbedFooterBuilder().WithText($"ID: {client.Id}"))
            .Build();

        if (string.IsNullOrEmpty(host))
            await SendMessage(connection, [embed]);

        var component = new ComponentBuilder()
            .WithButton(new ButtonBuilder()
                .WithLabel("Manage Integrations")
                .WithUrl($"{host}/settings/integrations")
                .WithStyle(ButtonStyle.Link));

        await SendMessage(connection, [embed], component.Build());
    }

    private async Task<MessageComponent?> MonitoredSeriesComponents(Guid? id)
    {
        var host = await settingsService.GetSettingAsync(ServerSettingKeys.Host);

        if (string.IsNullOrEmpty(host) || id == null) return null;

        return new ComponentBuilder()
            .WithButton(new ButtonBuilder()
                .WithLabel("Manage Monitored Series")
                .WithUrl($"{host}/monitored-series-detail/{id}")
                .WithStyle(ButtonStyle.Link))
            .Build();
    }

    private static List<EmbedFieldBuilder> BuildDefaultEmbedFields(DownloadInfo info)
    {
        var fields = new List<EmbedFieldBuilder>
        {
            new EmbedFieldBuilder()
                .WithName("Provider")
                .WithValue(info.Provider.ToString())
                .WithIsInline(true),
            new EmbedFieldBuilder()
                .WithName("Newly downloaded")
                .WithValue(info.Size)
                .WithIsInline(true),
            new EmbedFieldBuilder()
                .WithName("Total available")
                .WithValue(info.TotalSize)
                .WithIsInline(true),
            new EmbedFieldBuilder()
                .WithName("Location")
                .WithValue($"`{info.DownloadDir}`")
                .WithIsInline(false),
        };

        if (!string.IsNullOrEmpty(info.ReDownloadSize))
        {
            fields.Add(new EmbedFieldBuilder()
                .WithName("Re-download")
                .WithValue(info.ReDownloadSize)
                .WithIsInline(true));
        }

        return fields;
    }

    public override async Task CommunicateDownloadFailure(Connection connection, DownloadInfo info, Exception ex)
    {
        var progressText = info.Progress > 0
            ? $"{info.Progress:F1}% complete before failure"
            : "Failed before download started";

        var embed = new EmbedBuilder()
            .WithTitle("Download Failed")
            .WithDescription($"**{info.Name}**\n\n{ex.StackTrace}".Limit(MaxDescriptionLength))
            .WithColor(Color.Red)
            .WithTimestamp(DateTime.UtcNow)
            .WithFields(
                new EmbedFieldBuilder()
                    .WithName("Provider")
                    .WithValue(info.Provider.ToString())
                    .WithIsInline(true),
                new EmbedFieldBuilder()
                    .WithName("Progress")
                    .WithValue(progressText)
                    .WithIsInline(true))
            .WithFooter(new EmbedFooterBuilder().WithText($"ID: {info.Id}"));

        if (!string.IsNullOrEmpty(info.RefUrl))
            embed.WithUrl(info.RefUrl);

        if (!string.IsNullOrEmpty(info.ImageUrl))
            embed.WithImageUrl(info.ImageUrl);

        await SendMessage(connection, [embed.Build()]);
    }

    public override async Task CommunicateException(Connection connection, string message, Exception ex)
    {
        var embed = new EmbedBuilder()
            .WithTitle("An exception occurred!")
            .WithDescription($"**{message}**\n\n{ex.StackTrace}".Limit(MaxDescriptionLength))
            .WithColor(Color.Red)
            .WithTimestamp(DateTime.UtcNow)
            .WithFields(
                new EmbedFieldBuilder()
                    .WithName("Exception")
                    .WithValue(ex.Message)
                    .WithIsInline(true),
                new EmbedFieldBuilder()
                    .WithName("Source")
                    .WithValue(ex.Source ?? "N/A")
                    .WithIsInline(true),
                new EmbedFieldBuilder()
                    .WithName("Type")
                    .WithValue(ex.GetType().FullName ?? "N/A")
                    .WithIsInline(false))
            .Build();

        await SendMessage(connection, [embed]);
    }

    public override async Task CommunicateProviderEnabledSwitch(Connection connection, Provider provider)
    {
        var host = await settingsService.GetSettingAsync(ServerSettingKeys.Host);

        var providerMetadata = await unitOfWork.ProviderSettingsRepository.GetSettingsForProvider(provider, CancellationToken.None);
        var modifier = providerMetadata.IsEnabled ? "Enabled" : "Disabled";

        var embed = new EmbedBuilder()
            .WithTitle($"{provider.ToString()} {modifier}")
            .WithColor(providerMetadata.IsEnabled ? Color.Green : Color.Red)
            .WithTimestamp(DateTime.UtcNow);

        if (providerMetadata.IsEnabled)
        {
            embed =embed.WithDescription($"Provider {provider.ToString()} is now enabled");
        }
        else
        {
            embed = embed.WithDescription($"Provider {provider.ToString()} is now disabled")
                .WithFields(new EmbedFieldBuilder()
                    .WithIsInline(true)
                    .WithValue("Until")
                    .WithValue(DateTime.UtcNow.AddHours(2).ToString("dd/MM/yyyy HH:mm:ss")));
        }

        await SendMessage(connection, [embed.Build()], new ComponentBuilder()
            .WithButton(new ButtonBuilder()
                .WithLabel("Open Settings")
                .WithUrl($"{host}/settings#server")
                .WithStyle(ButtonStyle.Link))
            .Build());
    }

    public override Task CommunicateChaptersPurchased(Connection connection, ChapterPurchaseInfo info)
    {
        return SendPurchaseMessage(connection, info, "Chapters bought", Color.Green);
    }

    public override Task CommunicateChaptersNotPurchased(Connection connection, ChapterPurchaseInfo info)
    {
        return SendPurchaseMessage(connection, info, "New chapters to buy", Color.Orange);
    }

    private async Task SendPurchaseMessage(Connection connection, ChapterPurchaseInfo info, string title, Color colour)
    {
        var embed = new EmbedBuilder()
            .WithTitle(title)
            .WithDescription($"**{info.SeriesTitle}**\n\n{info.ToMessage(MaxPurchasesShown)}".Limit(MaxDescriptionLength))
            .WithColor(colour)
            .WithTimestamp(DateTime.UtcNow)
            .WithUrl(info.Url)
            .WithFields(new EmbedFieldBuilder()
                .WithName("Provider")
                .WithValue(info.Provider.ToString())
                .WithIsInline(true));

        if (info.TotalPrice > 0)
            embed.AddField("Total", $"{info.TotalPrice} points", true);

        if (!string.IsNullOrEmpty(info.CoverUrl))
            embed.WithThumbnailUrl(info.CoverUrl);

        if (!string.IsNullOrEmpty(info.ChapterCoverUrl))
            embed.WithImageUrl(info.ChapterCoverUrl);

        await SendMessage(connection, [embed.Build()], await MonitoredSeriesComponents(info.MonitoredSeriesId));
    }

    public override Task<List<FormFieldDefinition>> GetConfigurationFormControls(CancellationToken cancellationToken)
    {
        return Task.FromResult<List<FormFieldDefinition>>([
            new TextFieldDefinition
            {
                Key = WebhookKey.Key,
                ForceSingle = true,
                Validators = new FormValidatorsBuilder()
                    .WithStartsWith("https://discord.com/api/webhooks/")
                    .Build()
            },
            new TextFieldDefinition
            {
                Key = UsernameKey.Key,
            },
            new TextFieldDefinition
            {
                Key = AvatarKey.Key,
            }
        ]);
    }

    private async Task SendMessage(Connection connection, Embed[] embeds, MessageComponent? components = null)
    {
        var url = connection.Metadata.GetKey(WebhookKey);
        if (string.IsNullOrEmpty(url))
        {
            logger.LogWarning("No webhook URL provided for connection {Guid}, cannot send message", connection.Id);
            return;
        }

        var username = connection.Metadata.GetKey(UsernameKey);
        var avatar = connection.Metadata.GetKey(AvatarKey);

        using var client = await GetClientWithRetry(url);

        try
        {
            await client.SendMessageAsync(username: username, avatarUrl: avatar, embeds: embeds, components: components);
        }
        catch (Exception ex)
        {
            logger.LogError("Failed to send message to Discord webhook trying again in 1s: {Message}", ex.Message);
            await Task.Delay(1000);

            await client.SendMessageAsync(username: username, avatarUrl: avatar, embeds: embeds, components: components);
        }
    }

    private async Task<DiscordWebhookClient> GetClientWithRetry(string url)
    {
        try
        {
            return new DiscordWebhookClient(url);
        }
        catch (Exception ex)
        {
            logger.LogError("Failed to create the Discord webhook trying again in 1s: {Message}", ex.Message);
            await Task.Delay(1000);
            return new DiscordWebhookClient(url);
        }
    }
}
