using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.RateLimiting;
using System.Threading.Tasks;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Mnema.API.Content.Parsing;
using Mnema.API.Content.Providers;
using Mnema.API.Metadata;
using Mnema.Models.Entities.Content;
using Mnema.Models.Enums;
using Mnema.Models.Internal;
using Mnema.Providers.Extensions;
using Mnema.Providers.Repositories.Nyaa;
using Mnema.Providers.Services;
using NSubstitute;

namespace Mnema.Tests.Providers;

public class NyaaRateLimitTests
{
    private sealed class StubHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var content = request.RequestUri!.AbsolutePath.EndsWith(".torrent")
                ? $"d4:infod6:lengthi1e4:name5:a.cbz12:piece lengthi1e6:pieces20:{new string('a', 20)}ee"
                : "<rss><channel></channel></rss>";

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(Encoding.ASCII.GetBytes(content)),
            });
        }
    }

    [Fact]
    public async Task SearchesAndTorrentFiles_ShareTheLimiter()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddProviders();
        services.AddHttpClient(nameof(Provider.Nyaa)).ConfigurePrimaryHttpMessageHandler(() => new StubHandler());
        await using var provider = services.BuildServiceProvider();

        var factory = provider.GetRequiredService<IHttpClientFactory>();
        var limiter = provider.GetRequiredKeyedService<RateLimiter>(Provider.Nyaa);

        var repository = new NyaaRepository(factory, Substitute.For<IGroupedReleaseDetector>(),
            new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions())));
        await repository.SearchReleases("Spice and Wolf", 1, CancellationToken.None);
        Assert.Equal(1, limiter.GetStatistics()!.TotalSuccessfulLeases);

        var scanner = new ScannerService(Substitute.For<ILogger<ScannerService>>(), Substitute.For<System.IO.Abstractions.IFileSystem>(),
            Substitute.For<IParserService>(), new ApplicationConfiguration(), factory, new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions())),
            Substitute.For<IMetadataService>());
        var torrent = await scanner.ParseTorrentFile("https://nyaa.si/download/1.torrent", CancellationToken.None);

        Assert.Single(torrent.Files);
        Assert.Equal(2, limiter.GetStatistics()!.TotalSuccessfulLeases);

        // Cached, no request is made
        await scanner.ParseTorrentFile("https://nyaa.si/download/1.torrent", CancellationToken.None);
        Assert.Equal(2, limiter.GetStatistics()!.TotalSuccessfulLeases);
    }
}
