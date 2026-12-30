using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using Mnema.Common.Extensions;

namespace Mnema.Tests.Common.Extensions;

public class HttpClientExtensionsTests
{
    private readonly MemoryDistributedCache _cache = new(Options.Create(new MemoryDistributedCacheOptions()));
    private readonly RecordingHandler _handler = new();

    private HttpClient Client(string? baseAddress) => new(_handler)
    {
        BaseAddress = baseAddress == null ? null : new Uri(baseAddress),
    };

    [Theory]
    [InlineData("https://example.com", "/manga/tag", "https://example.com/manga/tag")]
    [InlineData("https://example.com", "manga/tag", "https://example.com/manga/tag")]
    [InlineData("https://example.com/", "/manga/tag", "https://example.com/manga/tag")]
    [InlineData("https://example.com/", "manga/tag", "https://example.com/manga/tag")]
    [InlineData("https://example.com", "", "https://example.com/")]
    [InlineData("https://example.com", "/images?page=1&limit=50", "https://example.com/images?page=1&limit=50")]
    [InlineData("https://example.com/api/", "manga", "https://example.com/api/manga")]
    [InlineData("https://example.com", "https://example.com/manga/tag", "https://example.com/manga/tag")]
    [InlineData("https://example.com", "https://other.example/feed", "https://other.example/feed")]
    [InlineData(null, "https://example.com/manga/tag", "https://example.com/manga/tag")]
    public async Task GetCachedString_KeyIsTheRequestedUrl(string? baseAddress, string url, string expectedKey)
    {
        var result = await Client(baseAddress).GetCachedStringAsync(url, _cache);

        Assert.True(result.IsOk);
        Assert.Equal(expectedKey, Assert.Single(_handler.Requests));
        Assert.Equal("[1]", await _cache.GetStringAsync(expectedKey));
    }

    [Fact]
    public async Task GetCachedString_SlashStylesShareAnEntry()
    {
        await Client("https://example.com").GetCachedStringAsync("/manga/tag", _cache);
        await Client("https://example.com/").GetCachedStringAsync("manga/tag", _cache);

        Assert.Single(_handler.Requests);
    }

    [Fact]
    public async Task GetCached_PrefixesTheVersion()
    {
        await Client("https://example.com").GetCachedAsync<List<int>>("/manga", _cache, cacheKeyVersion: "v2");

        Assert.NotNull(await _cache.GetAsync("v2https://example.com/manga"));
        Assert.Null(await _cache.GetAsync("https://example.com/manga"));
    }

    [Fact]
    public async Task RemoveCached_RemovesTheEntry()
    {
        var client = Client("https://example.com");
        await client.GetCachedAsync<List<int>>("/manga", _cache, cacheKeyVersion: "v2");

        await client.RemoveCachedAsync("/manga", _cache, cacheKeyVersion: "v2");

        Assert.Null(await _cache.GetAsync("v2https://example.com/manga"));
    }

    private sealed class RecordingHandler : HttpMessageHandler
    {
        public List<string> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request.RequestUri!.AbsoluteUri);

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("[1]") });
        }
    }
}
