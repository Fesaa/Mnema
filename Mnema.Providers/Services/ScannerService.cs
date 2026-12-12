using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Abstractions;
using System.IO.Compression;
using System.IO.Pipelines;
using System.Linq;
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
    ) : IScannerService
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

            logger.LogTrace("Adding {FileName} to on disk content. (Vol. {Volume} Ch. {Chapter})", entry,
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
        var error = await unitOfWork.ImportScanRepository.GetImportError(errorId, cancellationToken);
        if (error == null) return;

        var scan = await unitOfWork.ImportScanRepository.GetById(error.ImportScanId, ImportScanIncludes.Results , cancellationToken);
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

        await ProcessDirectory(scan, configuration.FullPath(error.Reference), alreadyScanned, cancellationToken);

        if (unitOfWork.HasChanges())
        {
            await unitOfWork.CommitAsync(cancellationToken);
            await unitOfWork.ImportScanRepository.DeleteError(errorId, cancellationToken);
        }

        await messageService.ScanUpdated(scan.Id, scan.Status);
    }

    [Queue(HangfireQueue.ImportScanQueue)]
    [DisableConcurrentExecution(timeoutInSeconds: 60 * 60)]
    public async Task ScanRoot(string path, CancellationToken cancellationToken)
    {
        if (await unitOfWork.ImportScanRepository.HasNonFinishedScan(path, cancellationToken))
        {
            logger.LogWarning("Scan already in progress for {Path}. Not processing further", path);
            return;
        }

        var toSkip = await unitOfWork.ImportScanRepository.GetAlreadyLinkedDirectoriesForRoot(path, cancellationToken);

        var importScan = new ImportScan
        {
            Source = ImportScanSource.Directory,
            RootDir = path,
            Status = ImportScanStatus.Started,
            Results = [],
            ImportErrors = [],
            StartedUtc = DateTime.UtcNow,
        };

        unitOfWork.ImportScanRepository.Add(importScan);
        await unitOfWork.CommitAsync(cancellationToken);
        await messageService.ScanUpdated(importScan.Id, importScan.Status);

        var started = Stopwatch.GetTimestamp();

        try
        {
            await ScanDirectory(importScan, configuration.FullPath(path), toSkip, cancellationToken);
            importScan.Status = ImportScanStatus.Finished;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Scan failed for {Path}", path);
            importScan.Status = ImportScanStatus.Failed;
        }
        finally
        {
            importScan.FinishedUtc = DateTime.UtcNow;

            try
            {
                await unitOfWork.CommitAsync(cancellationToken);
            }
            catch (Exception ex)
            {
                // Ensure the scan is still marked as failed
                logger.LogError(ex, "Failed to save the final state of the import scan");
                await unitOfWork.ImportScanRepository.MarkFailed(importScan.Id, CancellationToken.None);
            }

            importMetrics.RecordScan(importScan, Stopwatch.GetElapsedTime(started));

            await messageService.ScanUpdated(importScan.Id, importScan.Status);
        }
    }

    private async Task ScanDirectory(ImportScan scan, string path, HashSet<string> alreadyScanned, CancellationToken cancellationToken)
    {
        if (!fileSystem.Directory.Exists(path))
        {
            logger.LogWarning("Directory {Path} does not exist, cannot process scan further", path);
            scan.ImportErrors.Add(ImportError.UnknownDirectory(configuration.UserPath(path)));
            return;
        }

        var idx = 0;

        foreach (var directory in fileSystem.Directory.EnumerateDirectories(path, "*", SearchOption.TopDirectoryOnly))
        {
            if (cancellationToken.IsCancellationRequested) return;

            if (alreadyScanned.Contains(configuration.UserPath(directory))) continue;

            try
            {
                await ProcessDirectory(scan, directory, alreadyScanned, cancellationToken);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Failed to process directory {Path}", directory);
                scan.ImportErrors.Add(ImportError.FromException(configuration.UserPath(directory), ex));
            }

            if (idx++ % 5 == 0)
            {
                await unitOfWork.CommitAsync(cancellationToken);
                await messageService.ScanUpdated(scan.Id, scan.Status, scan.Results.Count + scan.ImportErrors.Count);
            }
        }

        await unitOfWork.CommitAsync(cancellationToken);
    }

    private async Task ProcessDirectory(ImportScan scan, string path, HashSet<string> alreadyScanned, CancellationToken cancellationToken)
    {
        var files = fileSystem.Directory.EnumerateFiles(path, "*", SearchOption.TopDirectoryOnly)
            .Where(parserService.IsSupportedFile)
            .ToList();
        if (files.Count == 0)
        {
            logger.LogTrace("No files found in directory {Path}, scanning subdirectories", path);
            await ScanDirectory(scan, path, alreadyScanned, cancellationToken);
            return;
        }

        var extensions = files
            .Select(f => fileSystem.Path.GetExtension(f))
            .Where(ext => ext.ContentFormatFromFileExt() != null)
            .Distinct()
            .ToList();
        if (extensions.Count > 1)
        {
            logger.LogWarning("Directory {Path} contains files with different extensions: {Extensions}", path, extensions);
            scan.ImportErrors.Add(ImportError.MixedContentFormats(configuration.UserPath(path), extensions));
            return;
        }

        var contentFormat = extensions.FirstOrDefault()?.ContentFormatFromFileExt();
        if (contentFormat is null)
        {
            logger.LogWarning("Directory {Path} contains files with unknown content format: {Extension}", path, extensions[0]);
            scan.ImportErrors.Add(ImportError.FailedToParseContentFormat(configuration.UserPath(path), PathHelper.ToRelative(files[0], path)));
            return;
        }

        var onDiskContent = ParseContent(files[0], contentFormat.Value);
        if (string.IsNullOrEmpty(onDiskContent.SeriesName))
        {
            logger.LogWarning("Directory {Path} contains files with unknown series name: {Extension}", path, extensions[0]);
            scan.ImportErrors.Add(ImportError.FailedToParseSeries(configuration.UserPath(path), PathHelper.ToRelative(files[0], path)));
            return;
        }

        logger.LogTrace("Adding directory {Path} to scan. Series: {SeriesName}", path, onDiskContent.SeriesName);
        var userPath = configuration.UserPath(path);
        var (baseDir, directoryName) = PathHelper.SplitLastSegment(userPath);

        var result = new ImportScanResult
        {
            ExternalId = userPath,
            BaseDir = baseDir,
            DirectoryName = directoryName,
            Status = ImportResultStatus.Queued,
            ParsedSeriesName = onDiskContent.SeriesName,
            ParsedHardcoverId = ExternalIdParser.GetHardcoverSeriesId(onDiskContent.ComicInfo?.Web),
            ParsedMangaBakaId = ExternalIdParser.GetMangaBakaId(onDiskContent.ComicInfo?.Web),
            Files = files.Select(f => configuration.UserPath(f)).ToList(),
        };

        result.Metadata.SetKey(ImportResultKeys.ContentFormat, contentFormat.Value);
        result.Metadata.SetKey(ImportResultKeys.Format, extensions[0] == ".epub" ? Format.Epub : Format.Archive);

        if (result.ParsedMangaBakaId <= 0)
        {
            var aniListId = ExternalIdParser.GetAniListId(onDiskContent.ComicInfo?.Web);
            var malId = ExternalIdParser.GetMalId(onDiskContent.ComicInfo?.Web);

            var mangaBakaId = await mangabakaMetadataService.FindMangabakaSeries(aniListId, malId, cancellationToken);
            if (mangaBakaId != null)
            {
                result.ParsedMangaBakaId = mangaBakaId.Value;
            }
        }

        result.MatchConfidence = result is { ParsedMangaBakaId: <= 0, ParsedHardcoverId: <= 0 }
            ? ImportMatchConfidence.None
            : ImportMatchConfidence.Exact;

        await LinkMonitoredSeries(result, cancellationToken);

        scan.Results.Add(result);
    }

    private async Task LinkMonitoredSeries(ImportScanResult result, CancellationToken cancellationToken)
    {
        var match = await unitOfWork.MonitoredSeriesRepository.GetByMetadataIds(result.ParsedHardcoverId.ToString(), result.ParsedMangaBakaId.ToString(), cancellationToken)
            ?? await unitOfWork.MonitoredSeriesRepository.GetByTitle(result.ParsedSeriesName, Provider.Nyaa, cancellationToken);

        if (match != null)
        {
            result.MonitoredSeriesId = match.Id;
            result.Status = ImportResultStatus.Imported;
        }
    }

}
