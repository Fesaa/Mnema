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
    INamingService namingService,
    HttpClient httpClient,
    IDistributedCache cache,
    IUnitOfWork unitOfWork,
    IMessageService messageService,
    IMangabakaMetadataService mangabakaMetadataService,
    IMetadataService metadataService,
    ImportMetrics importMetrics
    ) : IImportScanner<string, string>(logger, unitOfWork, messageService, mangabakaMetadataService, importMetrics), IScannerService
{

    private static readonly BencodeParser BencodeParser = new();
    private static readonly StreamPipeReaderOptions StreamPipeReaderOptions = new();
    private static readonly DistributedCacheEntryOptions CacheEntryOptions = new()
    {
        AbsoluteExpirationRelativeToNow = TimeSpan.FromDays(1),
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

            Logger.LogTrace("Adding {FileName} to on disk content. (Vol. {Volume} Ch. {Chapter})", entry,
                content.Volume, content.Chapter);

            contents.Add(content);
        }

        return contents;
    }

    private OnDiskContent ParseContent(string path, ContentFormat contentFormat)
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

        if (string.IsNullOrEmpty(content.Chapter))
        {
            var chapter = parserService.ParseChapter(file, contentFormat);
            content.Chapter = parserService.IsDefaultChapter(chapter) ? string.Empty : chapter;
        }


        return content;
    }

    public async Task<ParsedTorrentInfo> ParseTorrentFile(string remoteUrl, CancellationToken cancellationToken)
    {
        var cacheKey = $"{remoteUrl}";

        var cached = await cache.GetAsJsonAsync<ParsedTorrentInfo>(cacheKey, cancellationToken);
        if (cached != null)
            return cached;

        var stream = await httpClient.GetStreamAsync(remoteUrl, cancellationToken);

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

        await cache.SetAsJsonAsync(remoteUrl, info, CacheEntryOptions, cancellationToken);

        return info;
    }

    public async Task Retry(Guid errorId, CancellationToken cancellationToken)
    {
        var error = await UnitOfWork.ImportScanRepository.GetImportError(errorId, cancellationToken);
        if (error == null) return;

        var scan = await UnitOfWork.ImportScanRepository.GetById(error.ImportScanId, ImportScanIncludes.Results , cancellationToken);
        if (scan == null) return;

        if (error.Type is ImportErrorType.GenericException)
        {
            throw new BadRequestException("Cannot retry generic exceptions");
        }

        if (scan.Source != ImportScanSource.Directory)
        {
            throw new BadRequestException("Only errors of directory scans can be retried, start a new import instead");
        }

        var alreadyScanned = scan.Results.Select(r => r.ExternalId).ToHashSet();
        var known = await UnitOfWork.MonitoredSeriesRepository.GetExternalIdLookup(cancellationToken);

        await foreach (var directory in FindSeriesDirectories(scan, configuration.FullPath(error.Reference), alreadyScanned, cancellationToken))
        {
            await Process(scan.RootDir ?? string.Empty, scan, directory, known, cancellationToken);
        }

        if (UnitOfWork.HasChanges())
        {
            await UnitOfWork.CommitAsync(cancellationToken);
            await UnitOfWork.ImportScanRepository.DeleteError(errorId, cancellationToken);
        }

        await MessageService.ScanUpdated(scan.Id, scan.Status);
    }

    [Queue(HangfireQueue.ImportScanQueue)]
    [DisableConcurrentExecution(timeoutInSeconds: 60 * 60)]
    public Task ScanRoot(string path, CancellationToken cancellationToken)
    {
        return RunScan(path, cancellationToken);
    }

    protected override int CommitEvery => 5;

    protected override Task<bool> HasUnfinishedScan(string root, CancellationToken cancellationToken)
    {
        return UnitOfWork.ImportScanRepository.HasNonFinishedScan(root, cancellationToken);
    }

    protected override void ConfigureScan(string root, ImportScan scan)
    {
        scan.Source = ImportScanSource.Directory;
        scan.RootDir = root;
    }

    protected override async IAsyncEnumerable<ImportScanEntry<string>> Enumerate(string root, ImportScan scan, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var path = configuration.FullPath(root);
        if (!fileSystem.Directory.Exists(path))
        {
            Logger.LogWarning("Directory {Path} does not exist, cannot process scan further", path);
            scan.ImportErrors.Add(ImportError.UnknownDirectory(configuration.UserPath(path)));
            yield break;
        }

        var alreadyScanned = await UnitOfWork.ImportScanRepository.GetAlreadyLinkedDirectoriesForRoot(root, cancellationToken);

        foreach (var directory in fileSystem.Directory.EnumerateDirectories(path, "*", SearchOption.TopDirectoryOnly))
        {
            if (alreadyScanned.Contains(configuration.UserPath(directory))) continue;

            await foreach (var seriesDirectory in FindSeriesDirectories(scan, directory, alreadyScanned, cancellationToken))
            {
                yield return new ImportScanEntry<string>(seriesDirectory);
            }
        }
    }

    /// <summary>
    /// A directory containing files is a series. Without any files, its subdirectories are searched instead
    /// </summary>
    private async IAsyncEnumerable<string> FindSeriesDirectories(ImportScan scan, string path, HashSet<string> alreadyScanned,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (SupportedFiles(path).Count > 0)
        {
            yield return path;
            yield break;
        }

        Logger.LogTrace("No files found in directory {Path}, scanning subdirectories", path);

        foreach (var directory in fileSystem.Directory.EnumerateDirectories(path, "*", SearchOption.TopDirectoryOnly))
        {
            if (alreadyScanned.Contains(configuration.UserPath(directory))) continue;

            await foreach (var seriesDirectory in FindSeriesDirectories(scan, directory, alreadyScanned, cancellationToken))
            {
                yield return seriesDirectory;
            }
        }
    }

    private List<string> SupportedFiles(string path)
    {
        return fileSystem.Directory.EnumerateFiles(path, "*", SearchOption.TopDirectoryOnly)
            .Where(parserService.IsSupportedFile)
            .ToList();
    }

    protected override ImportError ErrorFor(string directory, Exception exception)
    {
        return ImportError.FromException(configuration.UserPath(directory), exception);
    }

    protected override ImportError FailureFor(string root, Exception exception)
    {
        return ImportError.FromException(root, exception);
    }

    protected override Task Process(string root, ImportScan scan, string path, ExternalIdLookup known, CancellationToken cancellationToken)
    {
        var files = SupportedFiles(path);

        var extensions = files
            .Select(f => fileSystem.Path.GetExtension(f))
            .Where(ext => ext.ContentFormatFromFileExt() != null)
            .Distinct()
            .ToList();
        if (extensions.Count > 1)
        {
            Logger.LogWarning("Directory {Path} contains files with different extensions: {Extensions}", path, extensions);
            scan.ImportErrors.Add(ImportError.MixedContentFormats(configuration.UserPath(path), extensions));
            return Task.CompletedTask;
        }

        var contentFormat = extensions.FirstOrDefault()?.ContentFormatFromFileExt();
        if (contentFormat is null)
        {
            Logger.LogWarning("Directory {Path} contains files with unknown content format", path);
            scan.ImportErrors.Add(ImportError.FailedToParseContentFormat(configuration.UserPath(path), PathHelper.ToRelative(files[0], path)));
            return Task.CompletedTask;
        }

        var onDiskContent = ParseContent(files[0], contentFormat.Value);
        if (string.IsNullOrEmpty(onDiskContent.SeriesName))
        {
            Logger.LogWarning("Directory {Path} contains files with unknown series name: {Extension}", path, extensions[0]);
            scan.ImportErrors.Add(ImportError.FailedToParseSeries(configuration.UserPath(path), PathHelper.ToRelative(files[0], path)));
            return Task.CompletedTask;
        }

        return AddResult(scan, path, files, extensions[0], contentFormat.Value, onDiskContent, known, cancellationToken);
    }

    private async Task AddResult(ImportScan scan, string path, List<string> files, string extension,
        ContentFormat contentFormat, OnDiskContent onDiskContent, ExternalIdLookup known, CancellationToken cancellationToken)
    {
        Logger.LogTrace("Adding directory {Path} to scan. Series: {SeriesName}", path, onDiskContent.SeriesName);
        var userPath = configuration.UserPath(path);
        var (baseDir, directoryName) = PathHelper.SplitLastSegment(userPath);

        var web = onDiskContent.ComicInfo?.Web;

        var result = new ImportScanResult
        {
            ExternalId = userPath,
            BaseDir = baseDir,
            DirectoryName = directoryName,
            Status = ImportResultStatus.Queued,
            ParsedSeriesName = onDiskContent.SeriesName,
            ParsedHardcoverId = ExternalIdParser.GetHardcoverSeriesId(web),
            ParsedMangaBakaId = ExternalIdParser.GetMangaBakaId(web),
            Files = files.Select(configuration.UserPath).ToList(),
        };

        result.Metadata.SetKey(ImportResultKeys.ContentFormat, contentFormat);
        result.Metadata.SetKey(ImportResultKeys.Format, extension == ".epub" ? Format.Epub : Format.Archive);

        result.ParsedMangaBakaId = await ResolveMangaBakaId(result.ParsedMangaBakaId,
            ExternalIdParser.GetAniListId(web), ExternalIdParser.GetMalId(web), cancellationToken);

        result.MatchConfidence = ConfidenceOf(result);

        SkipIfMonitored(result, known);

        scan.Results.Add(result);
    }
}
