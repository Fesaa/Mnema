using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Abstractions;
using System.IO.Compression;
using System.IO.Pipelines;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using System.Xml.Serialization;
using BencodeNET.Parsing;
using BencodeNET.Torrents;
using Hangfire;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using Mnema.API.Content.Parsing;
using Mnema.API.Content.Scanning;
using Mnema.API.Data;
using Mnema.API.Metadata;
using Mnema.API.Metrics;
using Mnema.API.Monitoring;
using Mnema.API.Notifications;
using Mnema.API.Scheduling;
using Mnema.Common.Exceptions;
using Mnema.Common.Extensions;
using Mnema.Common.Helpers;
using Mnema.Models.Entities.Scanner;
using Mnema.Models.Enums;
using Mnema.Models.External;
using Mnema.Models.Internal;
using Mnema.Models.Publication;

namespace Mnema.Providers.Services;

public class ScannerService(
    ILogger<ScannerService> logger,
    IFileSystem fileSystem,
    IParserService parserService,
    ApplicationConfiguration configuration,
    IHttpClientFactory httpClientFactory,
    IDistributedCache cache,
    IMetadataService metadataService
    ) : IScannerService
{

    private const string TorrentCachePrefix = "v1:";

    private static readonly BencodeParser BencodeParser = new();
    private static readonly StreamPipeReaderOptions StreamPipeReaderOptions = new();
    private static readonly DistributedCacheEntryOptions CacheEntryOptions = new()
    {
        AbsoluteExpirationRelativeToNow = TimeSpan.FromDays(30),
    };

    public List<OnDiskContent> ScanDirectory(string path, ContentFormat contentFormat, Format format,
        CancellationToken cancellationToken)
    {
        return ScanDirectoryInternal(configuration.FullPath(path), contentFormat, format, cancellationToken);
    }

    private List<OnDiskContent> ScanDirectoryInternal(string fullPath, ContentFormat contentFormat, Format format,
        CancellationToken cancellationToken)
    {
        if (!fileSystem.Directory.Exists(fullPath)) return [];

        var extensions = parserService.FileExtensionsForFormat(format);
        var contents = new List<OnDiskContent>();

        foreach (var entry in fileSystem.Directory.EnumerateFileSystemEntries(fullPath))
        {
            if (cancellationToken.IsCancellationRequested) return [];

            if (fileSystem.Directory.Exists(entry))
            {
                contents.AddRange(ScanDirectoryInternal(entry, contentFormat, format, cancellationToken));
                continue;
            }

            var extension = Path.GetExtension(entry);
            if (!extensions.IsMatch(extension)) continue;

            var content = ParseContent(entry, contentFormat);

            logger.LogTrace("Adding {FileName} to on disk content. (Vol. {Volume} Ch. {Chapter})", entry,
                content.Volume, content.Chapter);

            contents.Add(content);
        }

        return contents;
    }

    public OnDiskContent ParseContent(string path, ContentFormat contentFormat)
    {
        var file = Path.GetFileName(path);

        var content = new OnDiskContent
        {
            Path = path,
            FileName = file,
            ComicInfo = metadataService.ParseComicInfoFromFile(path)
        };

        if (content.ComicInfo != null)
        {
            content.SeriesName = content.ComicInfo.Series;
            content.Volume = content.ComicInfo.Volume;
            content.Chapter = content.ComicInfo.Number;
        }

        if (string.IsNullOrEmpty(content.SeriesName))
            content.SeriesName = parserService.ParseSeries(file, contentFormat);

        if (string.IsNullOrEmpty(content.Volume))
        {
            var volume = parserService.ParseVolume(file, contentFormat);
            content.Volume = parserService.IsLooseLeafVolume(volume) ? string.Empty : volume;
        }

        var isWholeVolume = contentFormat is ContentFormat.Book or ContentFormat.LightNovel
                            && !string.IsNullOrEmpty(content.ComicInfo?.Volume);
        if (string.IsNullOrEmpty(content.Chapter) && !isWholeVolume)
        {
            var chapter = parserService.ParseChapter(file, contentFormat);
            content.Chapter = parserService.IsDefaultChapter(chapter) ? string.Empty : chapter;
        }


        return content;
    }

    public async Task<ParsedTorrentInfo> ParseTorrentFile(string remoteUrl, CancellationToken cancellationToken)
    {
        var cacheKey = $"{TorrentCachePrefix}{remoteUrl}";

        var cached = await cache.GetAsJsonAsync<ParsedTorrentInfo>(cacheKey, cancellationToken);
        if (cached != null)
            return cached;

        var httpClient = httpClientFactory.CreateClient(nameof(Provider.Nyaa));
        await using var stream = await httpClient.GetStreamAsync(remoteUrl, cancellationToken);

        var torrent = await BencodeParser.ParseAsync<Torrent>(stream, StreamPipeReaderOptions, cancellationToken);

        var files = torrent.FileMode switch
        {
            TorrentFileMode.Unknown => [],
            TorrentFileMode.Single => [
                new TorrentFile(torrent.DisplayName, torrent.File.FileName, torrent.TotalSize)
            ],
            TorrentFileMode.Multi => torrent.Files
                .Select(f => new TorrentFile(f.FileName, Path.Join(torrent.DisplayName, f.FullPath), f.FileSize))
                .ToList(),

            _ => throw new ArgumentOutOfRangeException(nameof(torrent.FileMode), torrent.FileMode, null)
        };

        var info = new ParsedTorrentInfo(torrent.TotalSize.AsHumanReadableSize(), files);

        await cache.SetAsJsonAsync(cacheKey, info, CacheEntryOptions, cancellationToken);

        return info;
    }
}
