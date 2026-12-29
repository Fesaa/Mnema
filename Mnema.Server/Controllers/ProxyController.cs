using System;
using System.Net.Http;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OutputCaching;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.Logging;
using Mnema.API.Content.Covers;
using Mnema.Common.Exceptions;
using Mnema.Common.Extensions;
using Mnema.Models.Enums;
using Mnema.Models.Internal;
using Mnema.Server.Configuration;

namespace Mnema.Server.Controllers;

public class ProxyController(ILogger<ProxyController> logger, IHttpClientFactory httpClientFactory, ICoverService coverService) : BaseApiController
{
    private static readonly FileExtensionContentTypeProvider FileTypeProvider = new();

    [HttpGet("mangadex/covers/{id}/{fileName}")]
    [OutputCache(PolicyName = CacheProfiles.OneWeek, VaryByRouteValueNames = ["id", "fileName"])]
    public async Task<IActionResult> GetMangadexCover(string id, string fileName)
    {
        FileTypeProvider.TryGetContentType(fileName, out var contentType);

        var url = $"https://uploads.mangadex.org/covers/{id}/{fileName}";
        var client = httpClientFactory.CreateClient(nameof(Provider.Mangadex));

        try
        {
            var response = await client.GetStreamAsync(url);

            return File(response, contentType ?? "image/jpeg");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to get mangadex cover @ {Url}", url.CleanForLogging());

            // TODO: Use fallback image
            throw new MnemaException("Failed to get image from mangadex", ex);
        }
    }

    [HttpGet("webtoon/covers/{date}/{id}/{fileName}")]
    [OutputCache(PolicyName = CacheProfiles.OneWeek, VaryByRouteValueNames = ["id", "fileName", "date"])]
    public async Task<IActionResult> GetWebtoonCover(string id, string fileName, string date)
    {
        FileTypeProvider.TryGetContentType(fileName, out var contentType);

        var url = $"{SharedConstants.WebtoonImageBase}{date}/{id}/{fileName}";
        var client = httpClientFactory.CreateClient(nameof(Provider.Webtoons));

        try
        {
            var response = await client.GetStreamAsync(url);

            return File(response, contentType ?? "image/jpeg");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to get webtoon cover @ {Url}", url.CleanForLogging());

            // TODO: Use fallback image
            throw new MnemaException("Failed to get image from webtoon", ex);
        }
    }

    [HttpGet("dynasty/covers/{id1}/{id2}/{id3}/{size}/{fileName}")]
    [OutputCache(PolicyName = CacheProfiles.OneWeek, VaryByRouteValueNames = ["id1", "id2", "id3", "size", "fileName"])]
    public async Task<IActionResult> GetDynastyCover(string id1, string id2, string id3, string size, string fileName)
    {
        FileTypeProvider.TryGetContentType(fileName, out var contentType);

        var url = $"{SharedConstants.DynastyImageBase}{id1}/{id2}/{id3}/{size}/{fileName}";
        var client = httpClientFactory.CreateClient(nameof(Provider.Dynasty));

        try
        {
            var response = await client.GetStreamAsync(url);

            return File(response, contentType ?? "image/jpeg");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to get dynasty cover @ {Url}", url.CleanForLogging());

            // TODO: Use fallback image
            throw new MnemaException("Failed to get image from dynasty", ex);
        }
    }

    [HttpGet("tappytoon/covers/series/{id:int}/{fileName}")]
    [OutputCache(PolicyName = CacheProfiles.OneWeek, VaryByRouteValueNames = ["id", "fileName"])]
    public Task<IActionResult> GetTappyToonSeriesCover(int id, string fileName)
    {
        return GetTappyToonCover($"{SharedConstants.TappyToonSeriesImageBase}{id}/{fileName}", fileName);
    }

    [HttpGet("tappytoon/covers/episode/{id:int}/{fileName}")]
    [OutputCache(PolicyName = CacheProfiles.OneWeek, VaryByRouteValueNames = ["id", "fileName"])]
    public Task<IActionResult> GetTappyToonEpisodeCover(int id, string fileName)
    {
        return GetTappyToonCover($"{SharedConstants.TappyToonEpisodeImageBase}{id}/{fileName}", fileName);
    }

    [HttpGet("tappytoon/covers/comics/{id:int}/thumbnails/{fileName}")]
    [OutputCache(PolicyName = CacheProfiles.OneWeek, VaryByRouteValueNames = ["id", "fileName"])]
    public Task<IActionResult> GetTappyToonComicsCover(int id, string fileName)
    {
        return GetTappyToonCover($"{SharedConstants.TappyToonComicsImageBase}{id}/thumbnails/{fileName}", fileName);
    }

    private async Task<IActionResult> GetTappyToonCover(string url, string fileName)
    {
        FileTypeProvider.TryGetContentType(fileName, out var contentType);

        var client = httpClientFactory.CreateClient(nameof(Provider.TappyToon));

        try
        {
            var response = await client.GetStreamAsync(url);

            return File(response, contentType ?? "image/jpeg");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to get tappytoon cover @ {Url}", url.CleanForLogging());

            // TODO: Use fallback image
            throw new MnemaException("Failed to get image from tappytoon", ex);
        }
    }

    [HttpGet("fallback")]
    public async Task<IActionResult> GetFallbackCover([FromQuery] string title, [FromQuery] ImageFallbackStyle? style = null)
    {
        using var image = await coverService.GetFallbackCover(title, style, HttpContext.RequestAborted);

        Response.Headers.CacheControl = "no-cache";
        return File(image.WebpsaveBuffer(q: 85), "image/webp");
    }
}
