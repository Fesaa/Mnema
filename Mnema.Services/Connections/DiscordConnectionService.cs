using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Discord;
using Discord.Webhook;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Mnema.API.Data;
using Mnema.API.Localization;
using Mnema.API.Settings;
using Mnema.Common;
using Mnema.Common.Extensions;
using Mnema.Common.Localization;
using Mnema.Models.DTOs.Content;
using Mnema.Models.DTOs.UI;
using Mnema.Models.Entities;
using Mnema.Models.Entities.Content;
using Mnema.Models.Enums;
using Mnema.Models.GenericForms;
using Mnema.Models.Internal;
using Mnema.Services.Localization;

namespace Mnema.Services.Connections;

internal class DiscordConnectionService(
    ILogger<DiscordConnectionService> logger,
    HttpClient httpClient,
    IUnitOfWork unitOfWork,
    ISettingsService settingsService,
    ILocalizationService localizationService
) : AbstractConnectionHandlerService
{
    [FormField(ForceSingle = true), FormStartsWith("https://discord.com/api/webhooks/")]
    private static readonly IMetadataKey<string?> WebhookKey = MetadataKeys.OptionalString("webhook");
    [FormField]
    private static readonly IMetadataKey<string?> UsernameKey = MetadataKeys.OptionalString("username");
    [FormField]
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
        var localizer = await localizationService.GetLocalizerAsync();

        var embed = new EmbedBuilder()
            .WithTitle(localizer["notifications.download-started.title"])
            .WithDescription($"**{info.Name}**\n\n{info.Description}".Limit(MaxDescriptionLength))
            .WithColor(Color.Blue) // Blue
            .WithTimestamp(DateTime.UtcNow)
            .WithFields(BuildDefaultEmbedFields(localizer, info))
            .WithFooter(new EmbedFooterBuilder().WithText($"ID: {info.Id}"));

        if (!string.IsNullOrEmpty(info.RefUrl))
            embed.WithUrl(info.RefUrl);

        if (!string.IsNullOrEmpty(info.ImageUrl))
            embed.WithImageUrl(info.ImageUrl);

        await SendMessage(connection, [embed.Build()], await MonitoredSeriesComponents(localizer, info.MonitoredSeriesId));
    }

    public override async Task CommunicateDownloadFinished(Connection connection, DownloadInfo info)
    {
        var localizer = await localizationService.GetLocalizerAsync();

        var embed = new EmbedBuilder()
            .WithTitle(info.Problems == null ? localizer["notifications.download-finished.title-discord"] : localizer["notifications.download-problems.title"])
            .WithDescription($"**{info.Name}**\n\n{info.Problems?.ToMessage(localizer) ?? info.Description}".Limit(MaxDescriptionLength))
            .WithColor(info.Problems == null ? Color.Green : Color.Orange)
            .WithTimestamp(DateTime.UtcNow)
            .WithFields(BuildDefaultEmbedFields(localizer, info))
            .WithFooter(new EmbedFooterBuilder().WithText($"ID: {info.Id}"));

        if (!string.IsNullOrEmpty(info.RefUrl))
            embed.WithUrl(info.RefUrl);

        if (!string.IsNullOrEmpty(info.ImageUrl))
            embed.WithImageUrl(info.ImageUrl);

        await SendMessage(connection, [embed.Build()], await MonitoredSeriesComponents(localizer, info.MonitoredSeriesId));
    }

    public override async Task CommunicateSubscriptionExhausted(Connection connection, DownloadInfo info)
    {
        var localizer = await localizationService.GetLocalizerAsync();

        var embed = new EmbedBuilder()
            .WithTitle(localizer["notifications.subscription-exhausted.title-discord"])
            .WithDescription($"**{info.Name}**\n\n{info.Description}".Limit(MaxDescriptionLength))
            .WithColor(Color.Gold)
            .WithTimestamp(DateTime.UtcNow)
            .WithFields(BuildDefaultEmbedFields(localizer, info))
            .WithFooter(new EmbedFooterBuilder().WithText($"ID: {info.Id}"));

        if (!string.IsNullOrEmpty(info.RefUrl))
            embed.WithUrl(info.RefUrl);

        if (!string.IsNullOrEmpty(info.ImageUrl))
            embed.WithImageUrl(info.ImageUrl);

        await SendMessage(connection, [embed.Build()], await MonitoredSeriesComponents(localizer, info.MonitoredSeriesId));
    }

    public override async Task CommunicateDownloadInfo(Connection connection, DownloadInfo info, LocalizedText title, LocalizedText description)
    {
        var localizer = await localizationService.GetLocalizerAsync();

        var embed = new EmbedBuilder()
            .WithTitle(title.Localize(localizer))
            .WithDescription(description.Localize(localizer).Limit(MaxDescriptionLength))
            .WithColor(Color.Blue)
            .WithTimestamp(DateTime.UtcNow)
            .WithFields(BuildDefaultEmbedFields(localizer, info))
            .WithFooter(new EmbedFooterBuilder().WithText($"ID: {info.Id}"));

        if (!string.IsNullOrEmpty(info.RefUrl))
            embed.WithUrl(info.RefUrl);

        if (!string.IsNullOrEmpty(info.ImageUrl))
            embed.WithImageUrl(info.ImageUrl);

        await SendMessage(connection, [embed.Build()], await MonitoredSeriesComponents(localizer, info.MonitoredSeriesId));
    }

    public override async Task CommunicateSeriesMonitored(Connection connection, MonitoredSeries series)
    {
        var localizer = await localizationService.GetLocalizerAsync();

        var embed = new EmbedBuilder()
            .WithTitle(localizer["notifications.series-monitored.title"])
            .WithDescription($"**{series.Title}**\n\n{series.Summary}".Limit(MaxDescriptionLength))
            .WithColor(Color.DarkGreen)
            .WithTimestamp(DateTime.UtcNow)
            .WithFooter(new EmbedFooterBuilder().WithText($"ID: {series.Id}"));

        if (!string.IsNullOrEmpty(series.RefUrl))
            embed.WithUrl(series.RefUrl);

        if (!string.IsNullOrEmpty(series.CoverUrl) && series.CoverUrl.StartsWith("http"))
            embed.WithImageUrl(series.CoverUrl);

        await SendMessage(connection, [embed.Build()], await MonitoredSeriesComponents(localizer, series.Id));
    }

    public override async Task CommunicateSeriesUnmonitored(Connection connection, MonitoredSeries series)
    {
        var localizer = await localizationService.GetLocalizerAsync();

        var embed = new EmbedBuilder()
            .WithTitle(localizer["notifications.series-unmonitored.title"])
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
        var localizer = await localizationService.GetLocalizerAsync();

        var embed = new EmbedBuilder()
            .WithTitle(localizer["notifications.too-many-chapters.title"])
            .WithDescription(
                localizer["notifications.too-many-chapters.summary", series.Title, amount])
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
                .WithLabel(localizer["notifications.buttons.open-downloads"])
                .WithUrl($"{host}/active-downloads")
                .WithStyle(ButtonStyle.Link))
            .Build());
    }

    public override async Task CommunicateIntegrationEvent(Connection connection, Integration client)
    {
        var host = await settingsService.GetSettingAsync(ServerSettingKeys.Host);
        var localizer = await localizationService.GetLocalizerAsync();

        var colour = client.IsFailed ? Color.Red : Color.Green;

        var embed = new EmbedBuilder()
            .WithTitle(client.IsFailed ? localizer["notifications.integration-locked.title"] : localizer["notifications.integration-unlocked.title"])
            .WithDescription(client.IsFailed
                ? localizer["notifications.integration-locked.summary", client.Name, client.FailedAt?.AddHours(1)!]
                : localizer["notifications.integration-unlocked.summary", client.Name])
            .WithColor(colour)
            .WithTimestamp(DateTime.UtcNow)
            .WithFooter(new EmbedFooterBuilder().WithText($"ID: {client.Id}"))
            .Build();

        if (string.IsNullOrEmpty(host))
            await SendMessage(connection, [embed]);

        var component = new ComponentBuilder()
            .WithButton(new ButtonBuilder()
                .WithLabel(localizer["notifications.buttons.manage-integrations"])
                .WithUrl($"{host}/settings/integrations")
                .WithStyle(ButtonStyle.Link));

        await SendMessage(connection, [embed], component.Build());
    }

    private async Task<MessageComponent?> MonitoredSeriesComponents(IStringLocalizer localizer, Guid? id)
    {
        var host = await settingsService.GetSettingAsync(ServerSettingKeys.Host);

        if (string.IsNullOrEmpty(host) || id == null) return null;

        return new ComponentBuilder()
            .WithButton(new ButtonBuilder()
                .WithLabel(localizer["notifications.buttons.manage-monitored-series"])
                .WithUrl($"{host}/monitored-series-detail/{id}")
                .WithStyle(ButtonStyle.Link))
            .Build();
    }

    private static List<EmbedFieldBuilder> BuildDefaultEmbedFields(IStringLocalizer localizer, DownloadInfo info)
    {
        var fields = new List<EmbedFieldBuilder>
        {
            new EmbedFieldBuilder()
                .WithName(localizer["notifications.fields.provider"])
                .WithValue(info.Provider.ToString())
                .WithIsInline(true),
            new EmbedFieldBuilder()
                .WithName(localizer["notifications.fields.newly-downloaded"])
                .WithValue(info.Size)
                .WithIsInline(true),
            new EmbedFieldBuilder()
                .WithName(localizer["notifications.fields.total-available"])
                .WithValue(info.TotalSize)
                .WithIsInline(true),
            new EmbedFieldBuilder()
                .WithName(localizer["notifications.fields.location"])
                .WithValue($"`{info.DownloadDir}`")
                .WithIsInline(false),
        };

        if (!string.IsNullOrEmpty(info.ReDownloadSize))
        {
            fields.Add(new EmbedFieldBuilder()
                .WithName(localizer["notifications.fields.re-download"])
                .WithValue(info.ReDownloadSize)
                .WithIsInline(true));
        }

        return fields;
    }

    public override async Task CommunicateDownloadFailure(Connection connection, DownloadInfo info, Exception ex)
    {
        var localizer = await localizationService.GetLocalizerAsync();

        var progressText = info.Progress > 0
            ? localizer["notifications.download-failed.progress", info.Progress]
            : localizer["notifications.download-failed.not-started"];

        var embed = new EmbedBuilder()
            .WithTitle(localizer["notifications.download-failed.title"])
            .WithDescription($"**{info.Name}**\n\n{ex.StackTrace}".Limit(MaxDescriptionLength))
            .WithColor(Color.Red)
            .WithTimestamp(DateTime.UtcNow)
            .WithFields(
                new EmbedFieldBuilder()
                    .WithName(localizer["notifications.fields.provider"])
                    .WithValue(info.Provider.ToString())
                    .WithIsInline(true),
                new EmbedFieldBuilder()
                    .WithName(localizer["notifications.fields.progress"])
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
        var localizer = await localizationService.GetLocalizerAsync();

        var embed = new EmbedBuilder()
            .WithTitle(localizer["notifications.exception.title"])
            .WithDescription($"**{message}**\n\n{ex.StackTrace}".Limit(MaxDescriptionLength))
            .WithColor(Color.Red)
            .WithTimestamp(DateTime.UtcNow)
            .WithFields(
                new EmbedFieldBuilder()
                    .WithName(localizer["notifications.fields.exception"])
                    .WithValue(ex.Message)
                    .WithIsInline(true),
                new EmbedFieldBuilder()
                    .WithName(localizer["notifications.fields.source"])
                    .WithValue(ex.Source ?? localizer["notifications.fields.not-available"].Value)
                    .WithIsInline(true),
                new EmbedFieldBuilder()
                    .WithName(localizer["notifications.fields.type"])
                    .WithValue(ex.GetType().FullName ?? localizer["notifications.fields.not-available"].Value)
                    .WithIsInline(false))
            .Build();

        await SendMessage(connection, [embed]);
    }

    public override async Task CommunicateProviderEnabledSwitch(Connection connection, Provider provider)
    {
        var host = await settingsService.GetSettingAsync(ServerSettingKeys.Host);
        var localizer = await localizationService.GetLocalizerAsync();

        var providerMetadata = await unitOfWork.ProviderSettingsRepository.GetSettingsForProvider(provider, CancellationToken.None);

        var embed = new EmbedBuilder()
            .WithTitle(providerMetadata.IsEnabled
                ? localizer["notifications.provider-enabled.title", provider.ToString()]
                : localizer["notifications.provider-disabled.title", provider.ToString()])
            .WithColor(providerMetadata.IsEnabled ? Color.Green : Color.Red)
            .WithTimestamp(DateTime.UtcNow);

        if (providerMetadata.IsEnabled)
        {
            embed =embed.WithDescription(localizer["notifications.provider-enabled.summary", provider.ToString()]);
        }
        else
        {
            embed = embed.WithDescription(localizer["notifications.provider-disabled.summary", provider.ToString()])
                .WithFields(new EmbedFieldBuilder()
                    .WithIsInline(true)
                    .WithName(localizer["notifications.fields.until"])
                    .WithValue(DateTime.UtcNow.AddHours(2).ToString("dd/MM/yyyy HH:mm:ss")));
        }

        await SendMessage(connection, [embed.Build()], new ComponentBuilder()
            .WithButton(new ButtonBuilder()
                .WithLabel(localizer["notifications.buttons.open-settings"])
                .WithUrl($"{host}/settings#server")
                .WithStyle(ButtonStyle.Link))
            .Build());
    }

    public override Task CommunicateChaptersPurchased(Connection connection, ChapterPurchaseInfo info)
    {
        return SendPurchaseMessage(connection, info, "notifications.chapters-bought.title", Color.Green);
    }

    public override Task CommunicateChaptersNotPurchased(Connection connection, ChapterPurchaseInfo info)
    {
        return SendPurchaseMessage(connection, info, "notifications.chapters-not-bought.title", Color.Orange);
    }

    private async Task SendPurchaseMessage(Connection connection, ChapterPurchaseInfo info, string titleKey, Color colour)
    {
        var localizer = await localizationService.GetLocalizerAsync();

        var embed = new EmbedBuilder()
            .WithTitle(localizer[titleKey])
            .WithDescription($"**{info.SeriesTitle}**\n\n{info.ToMessage(localizer, MaxPurchasesShown)}".Limit(MaxDescriptionLength))
            .WithColor(colour)
            .WithTimestamp(DateTime.UtcNow)
            .WithUrl(info.Url)
            .WithFields(new EmbedFieldBuilder()
                .WithName(localizer["notifications.fields.provider"])
                .WithValue(info.Provider.ToString())
                .WithIsInline(true));

        if (info.TotalPrice > 0)
            embed.AddField(localizer["notifications.fields.total"], localizer["notifications.points", info.TotalPrice].Value, true);

        if (!string.IsNullOrEmpty(info.CoverUrl))
            embed.WithThumbnailUrl(info.CoverUrl);

        if (!string.IsNullOrEmpty(info.ChapterCoverUrl))
            embed.WithImageUrl(info.ChapterCoverUrl);

        await SendMessage(connection, [embed.Build()], await MonitoredSeriesComponents(localizer, info.MonitoredSeriesId));
    }

    public override Task<List<FormFieldDefinition>> GetConfigurationFormControls(CancellationToken cancellationToken)
    {
        return Task.FromResult(FormGenerator.ForKeys(typeof(DiscordConnectionService)));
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
