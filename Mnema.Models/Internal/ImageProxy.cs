using System;
using System.Linq;
using Mnema.Models.Enums;

namespace Mnema.Models.Internal;

public static class ImageProxy
{
    private const string Prefix = "api/proxy/";
    private const string LegacyPrefix = "proxy/";

    private static readonly Route[] Routes =
    [
        new(Provider.Mangadex, "mangadex/covers/", SharedConstants.MangadexCoverBase),
        new(Provider.Webtoons, "webtoon/covers/", SharedConstants.WebtoonImageBase),
        new(Provider.Dynasty, "dynasty/covers/", SharedConstants.DynastyImageBase),
        new(Provider.TappyToon, "tappytoon/covers/series/", SharedConstants.TappyToonSeriesImageBase),
        new(Provider.TappyToon, "tappytoon/covers/episode/", SharedConstants.TappyToonEpisodeImageBase),
        new(Provider.TappyToon, "tappytoon/covers/comics/", SharedConstants.TappyToonComicsImageBase),
    ];

    public static string? ToProxied(string? url)
    {
        if (string.IsNullOrEmpty(url)) return url;
        if (url.StartsWith(LegacyPrefix, StringComparison.OrdinalIgnoreCase)) return $"api/{url}";

        var route = Routes.FirstOrDefault(r => url.StartsWith(r.Upstream, StringComparison.OrdinalIgnoreCase));
        return route == null ? url : $"{Prefix}{route.Path}{WithoutQuery(url[route.Upstream.Length..])}";
    }

    /// <summary>
    /// Is backwards compatible with proxied urls saved in the DB
    /// </summary>
    /// <param name="url"></param>
    /// <returns></returns>
    public static string? ToUpstream(string? url)
    {
        if (string.IsNullOrEmpty(url)) return url;

        string path;
        if (url.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase))
        {
            path = url[Prefix.Length..];
        }
        else if (url.StartsWith(LegacyPrefix, StringComparison.OrdinalIgnoreCase))
        {
            path = url[LegacyPrefix.Length..];
        }
        else
        {
            return url;
        }

        var route = FindByPath(path);
        return route == null ? null : route.Upstream + path[route.Path.Length..];
    }

    public static ProxyTarget? Resolve(string path)
    {
        var route = FindByPath(path);
        if (route == null) return null;

        var segments = path[route.Path.Length..].Split('/');
        if (segments.Any(s => s is "" or "." or ".." || s.Contains('\\'))) return null;

        return new ProxyTarget(route.Provider, route.Upstream + string.Join('/', segments.Select(Uri.EscapeDataString)));
    }

    private static Route? FindByPath(string path)
    {
        return Routes.FirstOrDefault(r => path.StartsWith(r.Path, StringComparison.OrdinalIgnoreCase));
    }

    private static string WithoutQuery(string url)
    {
        var index = url.IndexOf('?');
        return index < 0 ? url : url[..index];
    }

    private sealed record Route(Provider Provider, string Path, string Upstream);
}

public sealed record ProxyTarget(Provider Provider, string Url);
