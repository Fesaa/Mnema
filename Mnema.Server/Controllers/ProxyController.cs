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

    [HttpGet("{source}/covers/{**path}")]
    [OutputCache(PolicyName = CacheProfiles.OneWeek, VaryByRouteValueNames = ["source", "path"])]
    public async Task<IActionResult> GetCover(string source, string path)
    {
        var target = ImageProxy.Resolve($"{source}/covers/{path}");
        if (target == null) return NotFound();

        FileTypeProvider.TryGetContentType(path, out var contentType);

        var client = httpClientFactory.CreateClient(target.Provider.ToString());

        try
        {
            var response = await client.GetStreamAsync(target.Url);

            return File(response, contentType ?? "image/jpeg");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to get {Provider} cover @ {Url}", target.Provider, target.Url.CleanForLogging());

            throw new MnemaException(ex, "errors.providers.image-failed", target.Provider);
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
