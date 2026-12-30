using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Hangfire;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Mnema.API.Connections;
using Mnema.API.Content.Providers;
using Mnema.API.Data;
using Mnema.API.Metrics;
using Mnema.API.Search;
using Mnema.API.Settings;
using Mnema.Common;
using Mnema.Common.Exceptions;
using Mnema.Common.Extensions;
using Mnema.Common.Metrics;
using Mnema.Models.DTOs.Content;
using Mnema.Models.Entities;
using Mnema.Models.Entities.Content;
using Mnema.Models.Enums;

namespace Mnema.Services;

internal class SearchService(ILogger<SearchService> logger, IServiceScopeFactory serviceScopeFactory,
    IConnectionService connectionService, IUnitOfWork unitOfWork, ISettingsService settingsService,
    SearchMetrics searchMetrics, ReleaseMetrics releaseMetrics) : ISearchService
{
    public async Task<PagedList<SearchResult>> Search(SearchRequest searchRequest, PaginationParams paginationParams,
        CancellationToken cancellationToken)
    {
        using var scope = serviceScopeFactory.CreateScope();

        var repository = scope.ServiceProvider.GetKeyedService<IContentRepository>(searchRequest.Provider);
        if (repository == null)
        {
            logger.LogWarning("No repository found for {Provider}, cannot search", searchRequest.Provider.ToString());
            throw new BadRequestException("errors.providers.unsupported", searchRequest.Provider);
        }

        return await MnemaMetrics.TimeAsync(
            () => repository.Search(searchRequest, paginationParams, cancellationToken),
            (ex, elapsed) => searchMetrics.RecordSearch(searchRequest.Provider, ex, elapsed));
    }

    public async Task<List<FeedRelease>> SearchReleases(List<Provider> providers, CancellationToken cancellationToken)
    {
        using var scope = serviceScopeFactory.CreateScope();

        List<FeedRelease> releases = [];

        foreach (var provider in providers)
        {
            var repository = scope.ServiceProvider.GetKeyedService<IContentRepository>(provider);
            if (repository == null)
            {
                logger.LogWarning("Repository for {Provider} not found, cannot find recently updated", provider.ToString());
                continue;
            }

            // Loaded after the check, a provider can save its own settings during it. I.e. renewed cookies
            ProviderSettings providerSettings;

            try
            {
                var recentlyUpdated = await MnemaMetrics.TimeAsync(
                    () => GetRecentlyUpdated(provider, repository, cancellationToken),
                    (ex, elapsed) => releaseMetrics.RecordFetch(provider, ex, elapsed));

                releases.AddRange(recentlyUpdated);

                providerSettings = await unitOfWork.ProviderSettingsRepository.GetSettingsForProvider(provider, cancellationToken);
                providerSettings.Settings.SetKey(ProviderSettings.ConsecutiveFailures, 0);
            }
            catch (Exception ex)
            {
                var errorMessage = $"Failed to search for recently updated for {provider.ToString()}: {ex.Message}";

                providerSettings = await unitOfWork.ProviderSettingsRepository.GetSettingsForProvider(provider, cancellationToken);
                var consecutiveFailures = providerSettings.Settings.Increment(ProviderSettings.ConsecutiveFailures, 1);

                logger.LogError("{ErrorMessage} - {ConsecutiveFailures} consecutive failures", errorMessage, consecutiveFailures);

                var disableAfter = await settingsService.GetSettingAsync(
                    ServerSettingKeys.AutoDisableProviderAfter, cancellationToken);
                if (consecutiveFailures >= disableAfter && disableAfter != 0)
                {
                    providerSettings.Settings.SetKey(ProviderSettings.Disable, true);
                    errorMessage += $" for {disableAfter} consecutive failures, disabling provider";
                    releaseMetrics.RecordProviderDisabled(provider);

                    connectionService.CommunicateProviderEnabledSwitch(provider);
                    BackgroundJob.Schedule(() => EnableProvider(provider, CancellationToken.None), TimeSpan.FromHours(2));
                }

                connectionService.CommunicateException(errorMessage, ex);
            }

            unitOfWork.ProviderSettingsRepository.Update(providerSettings);
        }

        await unitOfWork.CommitAsync(cancellationToken);

        return releases;
    }

    public async Task<List<FeedRelease>> SearchReleasesForSeries(MonitoredSeriesSlimDto series, MetadataBag? metadata = null, Action<string, float>? onTitle = null, CancellationToken cancellationToken = default)
        => (await SearchReleasePageForSeries(series, 1, metadata, onTitle, cancellationToken)).Releases;

    public async Task<ReleasePage> SearchReleasePageForSeries(MonitoredSeriesSlimDto series, int page, MetadataBag? metadata = null, Action<string, float>? onTitle = null, CancellationToken cancellationToken = default)
    {
        using var scope = serviceScopeFactory.CreateScope();

        var repository = scope.ServiceProvider.GetKeyedService<IContentRepository>(series.Provider);
        if (repository == null)
            throw new BadRequestException("errors.providers.no-release-search-on", series.Provider);

        var searchTitles = metadata?.GetKey(RequestConstants.SearchTitles).ToList() ?? [];
        if (searchTitles.Count == 0)
        {
            searchTitles = series.SearchTitles
                .Select(t => t.Title)
                .Prepend(series.TitleOverride.OrNonEmpty(series.Title))
                .ToList();
        }

        var titles = searchTitles
            .Where(t => !string.IsNullOrWhiteSpace(t))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        List<FeedRelease> releases = [];
        var hasMore = false;

        for (var i = 0; i < titles.Count; i++)
        {
            var title = titles[i];
            onTitle?.Invoke(title, (float)i / titles.Count);

            var result = await MnemaMetrics.TimeAsync(
                () => repository.SearchReleases(title, page, cancellationToken),
                (ex, elapsed) => searchMetrics.RecordSearch(series.Provider, ex, elapsed));

            releases.AddRange(result.Releases);
            hasMore |= result.HasMore;

            if (i < titles.Count - 1)
                await Task.Delay(TimeSpan.FromSeconds(1), cancellationToken);
        }

        return new ReleasePage(releases.DistinctBy(r => r.ReleaseId).ToList(), hasMore);
    }

    public async Task EnableProvider(Provider provider, CancellationToken cancellationToken)
    {
        var providerSettings = await unitOfWork.ProviderSettingsRepository.GetSettingsForProvider(provider, cancellationToken);

        providerSettings.Settings.SetKey(ProviderSettings.Disable, false);
        providerSettings.Settings.SetKey(ProviderSettings.ConsecutiveFailures, 0);
        unitOfWork.ProviderSettingsRepository.Update(providerSettings);

        await unitOfWork.CommitAsync(cancellationToken);

        connectionService.CommunicateProviderEnabledSwitch(provider);
    }

    private async Task<IList<FeedRelease>> GetRecentlyUpdated(Provider provider, IContentRepository repository,
        CancellationToken cancellationToken)
    {
        try
        {
            return await repository.GetRecentlyUpdated(cancellationToken);
        }
        catch (Exception ex)
        {
            logger.LogError("Failed to search for recently updated {Provider} - {Exception}. Retrying once after 5s",
                provider.ToString(), ex.Message);
        }

        await Task.Delay(TimeSpan.FromSeconds(5), cancellationToken);

        return await repository.GetRecentlyUpdated(cancellationToken);
    }
}
