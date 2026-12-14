using System;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Flurl;
using Microsoft.Extensions.DependencyInjection;
using Mnema.API.Content.Providers;
using Mnema.API.Data;
using Mnema.API.Metadata;
using Mnema.Common;
using Mnema.Common.Extensions;
using Mnema.Integrations.Kavita;
using Mnema.Models.DTOs.Content;
using Mnema.Models.Entities.Content;
using Mnema.Models.Enums;
using Mnema.Models.Internal;
using Mnema.Models.Publication;

namespace Mnema.Services;

internal sealed partial class UrlParserService(IServiceProvider serviceProvider, IUnitOfWork unitOfWork, IKavitaApiClientFactory kavitaApiClientFactory) : IUrlParserService
{
    public async Task<ParsedSeriesUrlDto?> ParseUrl(string url, CancellationToken cancellationToken = default)
    {
        var target = await ParseTarget(url, cancellationToken);
        if (target is null) return null;

        return target.MetadataProvider is { } metadataProvider
            ? await ResolveMetadataAsync(metadataProvider, target.ExternalId, cancellationToken)
            : await ResolveContentAsync(target.Provider!.Value, target.ExternalId, cancellationToken);
    }

    private async Task<ParsedSeriesUrlDto?> ResolveMetadataAsync(MetadataProvider metadataProvider, string externalId,
        CancellationToken cancellationToken)
    {
        var metadataService = serviceProvider.GetKeyedService<IMetadataProviderService>(metadataProvider);
        if (metadataService is null) return null;

        var series = await metadataService.GetSeries(externalId, MetadataBag.Empty, cancellationToken);
        if (series is null) return null;

        return new ParsedSeriesUrlDto
        {
            MetadataProvider = metadataProvider,
            ExternalId = series.Id,
            SeriesName = series.Title,
            Description = series.Summary,
            CoverUrl = GetCoverUrl(null, series),
        };
    }

    private async Task<ParsedSeriesUrlDto?> ResolveContentAsync(Provider provider, string externalId,
        CancellationToken cancellationToken)
    {
        var repository = serviceProvider.GetKeyedService<IRepository>(provider);
        if (repository is null) return null;

        var metadata = new MetadataBag();
        metadata.SetKey(RequestConstants.AllowPartialChapterData, true);

        var series = await repository.SeriesInfo(new DownloadRequestDto
        {
            Provider = provider,
            Id = externalId,
            BaseDir = string.Empty,
            TempTitle = string.Empty,
            Metadata = metadata,
        }, cancellationToken);

        return new ParsedSeriesUrlDto
        {
            Provider = provider,
            ExternalId = string.IsNullOrEmpty(series.Id) ? externalId : series.Id,
            SeriesName = series.Title,
            Description = series.Summary,
            CoverUrl = GetCoverUrl(provider, series),
        };
    }

    private static string? GetCoverUrl(Provider? provider, Series series)
    {
        var coverUrl = series.CoverUrl;
        if (string.IsNullOrEmpty(coverUrl))
            coverUrl = series.Chapters.FirstOrDefault()?.CoverUrl;

        if (string.IsNullOrEmpty(coverUrl)) return null;

        if (coverUrl.StartsWith("proxy", StringComparison.OrdinalIgnoreCase))
            return $"api/{coverUrl}";

        if (provider == Provider.Webtoons &&
            coverUrl.StartsWith(SharedConstants.WebtoonImageBase, StringComparison.OrdinalIgnoreCase))
        {
            var path = coverUrl[SharedConstants.WebtoonImageBase.Length..];
            var queryIndex = path.IndexOf('?');
            if (queryIndex >= 0) path = path[..queryIndex];

            return $"api/proxy/webtoon/covers/{path}";
        }

        return coverUrl;
    }

    private async Task<UrlTarget?> ParseTarget(string url, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(url)) return null;

        url = url.Trim();
        if (!url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
            !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            url = "https://" + url;
        }

        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return null;
        if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) return null;

        var host = uri.Host.ToLowerInvariant();
        var path = uri.AbsolutePath;

        if (host is "mangadex.org" or "www.mangadex.org")
        {
            var match = MangadexPathRegex().Match(path);
            return match.Success
                ? new UrlTarget(Provider.Mangadex, null, match.Groups["id"].Value)
                : null;
        }

        if (host is "dynasty-scans.com" or "www.dynasty-scans.com")
        {
            var match = DynastyPathRegex().Match(path);
            return match.Success
                ? new UrlTarget(Provider.Dynasty, null, $"/series/{match.Groups["slug"].Value}")
                : null;
        }

        if (host == "webtoons.com" || host.EndsWith(".webtoons.com", StringComparison.Ordinal))
        {
            return ParseWebtoons(uri);
        }

        if (host is "mangabaka.org" or "www.mangabaka.org")
        {
            var match = MangabakaPathRegex().Match(path);
            return match.Success
                ? new UrlTarget(null, MetadataProvider.Mangabaka, match.Groups["id"].Value)
                : null;
        }

        if (host is "hardcover.app" or "www.hardcover.app")
        {
            return ParseHardcover(path);
        }

        var kavita = await unitOfWork.IntegrationRepository.GetIntegrationAsync(IntegrationType.Kavita, cancellationToken);
        var kavitaUrl = kavita?.Metadata.GetKey(KavitaConfigurationProvider.UrlKey);
        if (kavita is not null && !string.IsNullOrEmpty(kavitaUrl) && url.StartsWith(kavitaUrl, StringComparison.OrdinalIgnoreCase))
        {
            return await ParseKavita(kavita, uri, cancellationToken);
        }

        return null;
    }

    private async Task<UrlTarget?> ParseKavita(Integration kavita, Uri uri, CancellationToken cancellationToken)
    {
        var kavitaUrl = kavita.Metadata.GetKey(KavitaConfigurationProvider.UrlKey);
        var match = KavitaSeriesRegex().Match(uri.AbsolutePath.RemovePrefix(kavitaUrl));
        if (!match.Success) return null;

        if (!int.TryParse(match.Groups["series"].Value, out var seriesId)) return null;

        var kavitaClient = kavitaApiClientFactory.Create(kavita.Metadata);
        if (kavitaClient is null) return null;

        var series = await kavitaClient.GetSeriesByIdAsync(seriesId, cancellationToken);
        if (series is null) return null;

        if (series.MangaBakaId is not null)
        {
            return new UrlTarget(null, MetadataProvider.Mangabaka, series.MangaBakaId.Value.ToString());
        }

        if (series.HardcoverId is not null)
        {
            return new UrlTarget(null, MetadataProvider.Hardcover, series.HardcoverId.Value.ToString());
        }

        return null;
    }

    private static UrlTarget? ParseWebtoons(Uri uri)
    {
        var segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length < 4 || !segments[0].Equals("en", StringComparison.OrdinalIgnoreCase)) return null;

        var isList = segments.Length == 4 && segments[3].Equals("list", StringComparison.OrdinalIgnoreCase);
        var isEpisode = segments.Length == 5
                        && segments[3].StartsWith("episode-", StringComparison.OrdinalIgnoreCase)
                        && segments[4].Equals("viewer", StringComparison.OrdinalIgnoreCase);

        if (!isList && !isEpisode) return null;

        var titleNo = WebtoonsTitleNoRegex().Match(uri.Query);
        if (!titleNo.Success) return null;

        return new UrlTarget(Provider.Webtoons, null,
            $"en/{segments[1]}/{segments[2]}/list?title_no={titleNo.Groups["id"].Value}");
    }

    private static UrlTarget? ParseHardcover(string path)
    {
        var match = HardcoverIdRegex().Match(path);
        if (match.Success)
            return new UrlTarget(null, MetadataProvider.Hardcover, match.Groups["id"].Value);

        match = HardcoverEditIdRegex().Match(path);
        if (match.Success)
            return new UrlTarget(null, MetadataProvider.Hardcover, match.Groups["id"].Value);

        match = HardcoverSlugRegex().Match(path);
        return match.Success
            ? new UrlTarget(null, MetadataProvider.Hardcover, match.Groups["slug"].Value)
            : null;
    }

    [GeneratedRegex(@"^/title/(?<id>[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12})(?:/|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex MangadexPathRegex();

    [GeneratedRegex(@"^/series/(?<slug>[^/]+)/?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DynastyPathRegex();

    [GeneratedRegex(@"[?&]title_no=(?<id>\d+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex WebtoonsTitleNoRegex();

    [GeneratedRegex(@"^/(?:[^/]+/)?(?<id>\d+)(?:/|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex MangabakaPathRegex();

    [GeneratedRegex(@"^/id/series/(?<id>\d+)(?:/|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex HardcoverIdRegex();

    [GeneratedRegex(@"^/series/(?<id>\d+)(?:/edit)?/?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex HardcoverEditIdRegex();

    [GeneratedRegex(@"^/series/(?<slug>[^/]+)/?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex HardcoverSlugRegex();

    [GeneratedRegex( @"^/library/(?<library>\d+)/series/(?<series>\d+)(?:/(?<kind>volume|chapter)/(?<item>\d+))?/?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex KavitaSeriesRegex();

    private sealed record UrlTarget(Provider? Provider, MetadataProvider? MetadataProvider, string ExternalId);
}
