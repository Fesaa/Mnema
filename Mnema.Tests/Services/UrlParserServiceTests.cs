using System.Threading;
using System.Threading.Tasks;
using JetBrains.Annotations;
using Microsoft.Extensions.DependencyInjection;
using Mnema.API.Content.Providers;
using Mnema.API.Data;
using Mnema.API.Metadata;
using Mnema.Common;
using Mnema.Integrations.Kavita;
using Mnema.Models.Entities.Content;
using Mnema.Models.DTOs.Content;
using Mnema.Models.Enums;
using Mnema.Models.Internal;
using Mnema.Models.Publication;
using Mnema.Services;
using NSubstitute;
using SeriesDto = Mnema.Integrations.Kavita.Client.SeriesDto;

namespace Mnema.Tests.Services;

[TestSubject(typeof(UrlParserService))]
public class UrlParserServiceTests
{
    private const string MangadexId = "0f9d2f79-2c14-4a8a-9f0b-123456789abc";

    [Theory]
    [InlineData(5, 7, MetadataProvider.Mangabaka, "5")]
    [InlineData(0, 7, MetadataProvider.Hardcover, "7")]
    [InlineData(0, 0, null, null)]
    public async Task ParseUrl_KavitaUrl_UsesTheIdThatIsSet(int mangaBakaId, int hardcoverId, MetadataProvider? provider, string? externalId)
    {
        var metadata = new MetadataBag();
        metadata.SetKey(KavitaConfigurationProvider.UrlKey, "https://kavita.example");
        var unitOfWork = Substitute.For<IUnitOfWork>();
        unitOfWork.IntegrationRepository.GetIntegrationAsync(IntegrationType.Kavita, Arg.Any<CancellationToken>())
            .Returns(new Integration { Name = "Kavita", Type = IntegrationType.Kavita, Metadata = metadata });

        var client = Substitute.For<IKavitaApiClient>();
        client.GetSeriesByIdAsync(3, Arg.Any<CancellationToken>())
            .Returns(new SeriesDto { Id = 3, MangaBakaId = mangaBakaId, HardcoverId = hardcoverId });
        var factory = Substitute.For<IKavitaApiClientFactory>();
        factory.Create(Arg.Any<MetadataBag>()).Returns(client);

        var (service, _, _) = CreateService(unitOfWork, factory);

        var result = await service.ParseUrl("https://kavita.example/library/1/series/3");

        Assert.Equal(provider, result?.MetadataProvider);
        Assert.Equal(externalId, result?.ExternalId);
    }

    [Fact]
    public async Task ParseUrl_MangadexUrl_ReturnsMangadexId()
    {
        var (service, _, _) = CreateService();

        var result = await service.ParseUrl($"https://mangadex.org/title/{MangadexId}/some-slug");

        Assert.NotNull(result);
        Assert.Equal(Provider.Mangadex, result.Provider);
        Assert.Null(result.MetadataProvider);
        Assert.Equal(MangadexId, result.ExternalId);
        Assert.Equal("content summary", result.Description);
        Assert.Equal($"{SharedConstants.MangadexCoverBase}{MangadexId}/cover.jpg", result.CoverUrl);
    }

    [Fact]
    public async Task ParseUrl_MangadexUrlWithoutScheme_ReturnsMangadexId()
    {
        var (service, _, _) = CreateService();

        var result = await service.ParseUrl($"mangadex.org/title/{MangadexId}");

        Assert.NotNull(result);
        Assert.Equal(Provider.Mangadex, result.Provider);
        Assert.Equal(MangadexId, result.ExternalId);
    }

    [Fact]
    public async Task ParseUrl_DynastyUrl_ReturnsSeriesPath()
    {
        var (service, _, _) = CreateService();

        var result = await service.ParseUrl("https://dynasty-scans.com/series/gal_and_gal_yuri");

        Assert.NotNull(result);
        Assert.Equal(Provider.Dynasty, result.Provider);
        Assert.Equal("/series/gal_and_gal_yuri", result.ExternalId);
        Assert.Equal($"{SharedConstants.DynastyImageBase}a/b/c/250/cover.jpg", result.CoverUrl);
    }

    [Fact]
    public async Task ParseUrl_WebtoonsListUrl_ReturnsListPath()
    {
        var (service, _, _) = CreateService();

        var result = await service.ParseUrl("https://www.webtoons.com/en/fantasy/tower-of-god/list?title_no=95");

        Assert.NotNull(result);
        Assert.Equal(Provider.Webtoons, result.Provider);
        Assert.Equal("en/fantasy/tower-of-god/list?title_no=95", result.ExternalId);
        Assert.Equal($"{SharedConstants.WebtoonImageBase}2024/1/cover.png", result.CoverUrl);
    }

    [Fact]
    public async Task ParseUrl_WebtoonsEpisodeUrl_RewritesToListPath()
    {
        var (service, _, _) = CreateService();

        var result = await service.ParseUrl(
            "https://www.webtoons.com/en/fantasy/tower-of-god/episode-1/viewer?title_no=95&episode_no=1");

        Assert.NotNull(result);
        Assert.Equal(Provider.Webtoons, result.Provider);
        Assert.Equal("en/fantasy/tower-of-god/list?title_no=95", result.ExternalId);
        Assert.Equal($"{SharedConstants.WebtoonImageBase}2024/1/cover.png", result.CoverUrl);
    }

    [Theory]
    [InlineData("https://mangabaka.org/1995")]
    [InlineData("https://mangabaka.org/manga/1995/Frieren-Beyond-Journey-s-End")]
    public async Task ParseUrl_MangabakaUrl_ReturnsMangabakaId(string url)
    {
        var (service, _, _) = CreateService();

        var result = await service.ParseUrl(url);

        Assert.NotNull(result);
        Assert.Null(result.Provider);
        Assert.Equal(MetadataProvider.Mangabaka, result.MetadataProvider);
        Assert.Equal("1995", result.ExternalId);
        Assert.Equal("https://example.com/cover.jpg", result.CoverUrl);
    }

    [Theory]
    [InlineData("https://hardcover.app/id/series/1033", "1033")]
    [InlineData("https://hardcover.app/series/1092/edit", "1092")]
    public async Task ParseUrl_HardcoverIdUrl_ReturnsHardcoverId(string url, string expectedId)
    {
        var (service, _, _) = CreateService();

        var result = await service.ParseUrl(url);

        Assert.NotNull(result);
        Assert.Null(result.Provider);
        Assert.Equal(MetadataProvider.Hardcover, result.MetadataProvider);
        Assert.Equal(expectedId, result.ExternalId);
        Assert.Equal("https://example.com/cover.jpg", result.CoverUrl);
    }

    [Fact]
    public async Task ParseUrl_HardcoverSlugUrl_ReturnsCanonicalId()
    {
        var (service, _, _) = CreateService();

        var result = await service.ParseUrl("https://hardcover.app/series/red-rising-saga");

        Assert.NotNull(result);
        Assert.Equal(MetadataProvider.Hardcover, result.MetadataProvider);
        Assert.Equal("1033", result.ExternalId);
        Assert.Equal("metadata summary", result.Description);
        Assert.Equal("https://example.com/cover.jpg", result.CoverUrl);
    }

    [Theory]
    [InlineData("https://example.com/series/123")]
    [InlineData("https://hardcover.app/books/the-way-of-kings")]
    [InlineData("https://mangadex.org/chapter/0f9d2f79-2c14-4a8a-9f0b-123456789abc")]
    [InlineData("")]
    [InlineData("not a url")]
    public async Task ParseUrl_UnsupportedUrl_ReturnsNull(string url)
    {
        var (service, _, _) = CreateService();

        var result = await service.ParseUrl(url);

        Assert.Null(result);
    }

    private static (UrlParserService Service, IRepository Repository, IMetadataProviderService MetadataProvider)
        CreateService(IUnitOfWork? unitOfWork = null, IKavitaApiClientFactory? kavitaFactory = null)
    {
        var repository = Substitute.For<IRepository>();
        repository.SeriesInfo(Arg.Any<DownloadRequestDto>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                var request = call.Arg<DownloadRequestDto>();

                return new Series
                {
                    Id = request.Id,
                    Title = "content series",
                    Summary = "content summary",
                    Status = PublicationStatus.Ongoing,
                    CoverUrl = request.Provider switch
                    {
                        Provider.Mangadex => $"{SharedConstants.MangadexCoverBase}{request.Id}/cover.jpg",
                        Provider.Dynasty => $"{SharedConstants.DynastyImageBase}a/b/c/250/cover.jpg",
                        _ => null,
                    },
                    Tags = [],
                    People = [],
                    Links = [],
                    Chapters = request.Provider == Provider.Webtoons
                        ?
                        [
                            new Chapter
                            {
                                Id = "1",
                                Title = "Chapter 1",
                                VolumeMarker = string.Empty,
                                ChapterMarker = "1",
                                CoverUrl = $"{SharedConstants.WebtoonImageBase}2024/1/cover.png",
                            }
                        ]
                        : [],
                };
            });

        var metadataProvider = Substitute.For<IMetadataProviderService>();
        metadataProvider.GetSeries(Arg.Any<string>(), MetadataBag.Empty, Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                var id = call.Arg<string>();
                return new Series
                {
                    Id = id == "red-rising-saga" ? "1033" : id,
                    Title = "metadata series",
                    Summary = "metadata summary",
                    Status = PublicationStatus.Ongoing,
                    CoverUrl = "https://example.com/cover.jpg",
                    Tags = [],
                    People = [],
                    Links = [],
                    Chapters = [],
                };
            });

        var services = new ServiceCollection();
        services.AddKeyedSingleton<IRepository>(Provider.Mangadex, repository);
        services.AddKeyedSingleton<IRepository>(Provider.Dynasty, repository);
        services.AddKeyedSingleton<IRepository>(Provider.Webtoons, repository);
        services.AddKeyedSingleton<IMetadataProviderService>(MetadataProvider.Hardcover, metadataProvider);
        services.AddKeyedSingleton<IMetadataProviderService>(MetadataProvider.Mangabaka, metadataProvider);

        return (new UrlParserService(services.BuildServiceProvider(), unitOfWork ?? Substitute.For<IUnitOfWork>(), kavitaFactory ?? Substitute.For<IKavitaApiClientFactory>()), repository, metadataProvider);
    }
}
