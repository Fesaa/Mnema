using System;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using Mnema.Models.DTOs.Content;
using Mnema.Models.Enums;
using Mnema.Models.Internal;
using Mnema.Models.Publication;

namespace Mnema.Tests.Models.Internal;

public class ImageProxyTests
{
    [Theory]
    [InlineData("https://uploads.mangadex.org/covers/id/a.png.256.jpg", "api/proxy/mangadex/covers/id/a.png.256.jpg", Provider.Mangadex)]
    [InlineData("https://webtoon-phinf.pstatic.net/2025_1/17_PNG/a.png", "api/proxy/webtoon/covers/2025_1/17_PNG/a.png", Provider.Webtoons)]
    [InlineData("https://dynasty-scans.com/system/tag_contents_covers/000/001/002/medium/a.jpg", "api/proxy/dynasty/covers/000/001/002/medium/a.jpg", Provider.Dynasty)]
    [InlineData("https://image-repository-cdn.tappytoon.com/series/1/a.jpg", "api/proxy/tappytoon/covers/series/1/a.jpg", Provider.TappyToon)]
    [InlineData("https://image-repository-cdn.tappytoon.com/episode/1/a.jpg", "api/proxy/tappytoon/covers/episode/1/a.jpg", Provider.TappyToon)]
    [InlineData("https://d1ed0vta5mrb00.cloudfront.net/comics/1/thumbnails/a.jpg", "api/proxy/tappytoon/covers/comics/1/thumbnails/a.jpg", Provider.TappyToon)]
    public void ProxiedUrls_RoundTrip(string upstream, string proxied, Provider provider)
    {
        Assert.Equal(proxied, ImageProxy.ToProxied(upstream));
        Assert.Equal(proxied, ImageProxy.ToProxied(proxied));
        Assert.Equal(upstream, ImageProxy.ToUpstream(proxied));
        Assert.Equal(upstream, ImageProxy.ToUpstream(upstream));
        Assert.Equal(new ProxyTarget(provider, upstream), ImageProxy.Resolve(proxied["api/proxy/".Length..]));
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("", "")]
    [InlineData("https://example.com/a.jpg?b=c", "https://example.com/a.jpg?b=c")]
    [InlineData("proxy/webtoon/covers/1/2/a.jpg", "api/proxy/webtoon/covers/1/2/a.jpg")]
    [InlineData("https://webtoon-phinf.pstatic.net/1/2/a.jpg?type=f160_151", "api/proxy/webtoon/covers/1/2/a.jpg")]
    public void ToProxied_HandlesOtherUrls(string? url, string? expected)
    {
        Assert.Equal(expected, ImageProxy.ToProxied(url));
    }

    [Fact]
    public void ToUpstream_HandlesSavedUrls()
    {
        Assert.Equal("https://webtoon-phinf.pstatic.net/1/2/a.jpg", ImageProxy.ToUpstream("proxy/webtoon/covers/1/2/a.jpg"));
        Assert.Null(ImageProxy.ToUpstream("api/proxy/other/a.jpg"));
    }

    [Theory]
    [InlineData("other/covers/a.jpg")]
    [InlineData("webtoon/covers/")]
    [InlineData("tappytoon/covers/series/../../a.jpg")]
    [InlineData("webtoon/covers/1//a.jpg")]
    [InlineData("webtoon/covers/..\\a.jpg")]
    public void Resolve_RefusesUnknownPaths(string path)
    {
        Assert.Null(ImageProxy.Resolve(path));
    }

    [Fact]
    public void Resolve_EscapesThePath()
    {
        Assert.Equal("https://webtoon-phinf.pstatic.net/1/a%20b%3Fc%23.jpg", ImageProxy.Resolve("webtoon/covers/1/a b?c#.jpg")?.Url);
    }

    [Fact]
    public void Json_SendsProxiedUrls_AndReadsUpstreamUrls()
    {
        const string upstream = "https://webtoon-phinf.pstatic.net/1/2/a.jpg";

        var json = JsonSerializer.Serialize(new UpdateCoversDto { ChapterIds = [], CoverUrl = upstream });
        Assert.Contains("\"api/proxy/webtoon/covers/1/2/a.jpg\"", json);
        Assert.Equal(upstream, JsonSerializer.Deserialize<UpdateCoversDto>(json)!.CoverUrl);

        Assert.Contains("\"CoverUrl\":null", JsonSerializer.Serialize(new MonitoredChapterDto()));
    }

    /// <summary>
    /// Fails if a new image url is added without the converter, the UI wouldn't be able to load all images
    /// </summary>
    [Fact]
    public void ImageUrlsSentToTheUi_UseTheConverter()
    {
        string[] suffixes = ["CoverUrl", "ImageUrl", "ThumbnailUrl", "BackgroundUrl", "OverlayUrl"];

        var missing = typeof(Series).Assembly.GetTypes()
            .Where(t => t.Namespace == typeof(Series).Namespace || t.Namespace?.StartsWith("Mnema.Models.DTOs") == true)
            // Only used for connections, which need the upstream url
            .Where(t => t != typeof(ChapterPurchaseInfo) && t != typeof(ScheduledSeries))
            .SelectMany(t => t.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            .Where(p => p.PropertyType == typeof(string) && suffixes.Any(s => p.Name.EndsWith(s, StringComparison.Ordinal))
                        || p.DeclaringType == typeof(CoverDto) && p.Name == nameof(CoverDto.Url))
            .Where(p => p.GetCustomAttribute<JsonConverterAttribute>()?.ConverterType != typeof(ImageUrlConverter))
            .Select(p => $"{p.DeclaringType!.Name}.{p.Name}");

        Assert.Empty(missing);
    }
}
