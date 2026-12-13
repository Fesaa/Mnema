using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Abstractions;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Hangfire;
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

public class DirectoryImporter(
    ILogger<DirectoryImporter> logger,
    IFileSystem fileSystem,
    IParserService parserService,
    ApplicationConfiguration configuration,
    IScannerService scannerService,
    IUnitOfWork unitOfWork,
    IMessageService messageService,
    IMangabakaMetadataService mangabakaMetadataService,
    ImportMetrics importMetrics
    ) : ImportRunner<string, string>(logger, unitOfWork, messageService, mangabakaMetadataService, importMetrics), IDirectoryImporter
{
    public async Task Retry(Guid errorId, CancellationToken cancellationToken)
    {
        var error = await UnitOfWork.ImportRunRepository.GetImportRunError(errorId, cancellationToken);
        if (error == null) return;

        var scan = await UnitOfWork.ImportRunRepository.GetById(error.ImportRunId, ImportRunIncludes.Results | ImportRunIncludes.ImportRunErrors, cancellationToken);
        if (scan == null) return;

        if (error.Type is ImportRunErrorType.GenericException)
        {
            throw new BadRequestException("Cannot retry generic exceptions");
        }

        if (scan.Source != ImportSource.Directory)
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
            await UnitOfWork.ImportRunRepository.DeleteError(errorId, cancellationToken);
        }

        await MessageService.ScanUpdated(scan.Id, scan.Status);
    }

    [Queue(HangfireQueue.ImportRunQueue)]
    [DisableConcurrentExecution(timeoutInSeconds: 60 * 60)]
    public Task ImportRoot(string path, CancellationToken cancellationToken)
    {
        return RunScan(path, cancellationToken);
    }

    protected override int CommitEvery => 5;

    protected override Task<bool> HasUnfinishedScan(string root, CancellationToken cancellationToken)
    {
        return UnitOfWork.ImportRunRepository.HasNonFinishedScan(root, cancellationToken);
    }

    protected override void ConfigureScan(string root, ImportRun scan)
    {
        scan.Source = ImportSource.Directory;
        scan.RootDir = root;
    }

    protected override async IAsyncEnumerable<ImportRunEntry<string>> Enumerate(string root, ImportRun scan, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var path = configuration.FullPath(root);
        if (!fileSystem.Directory.Exists(path))
        {
            Logger.LogWarning("Directory {Path} does not exist, cannot process scan further", path);
            scan.ImportRunErrors.Add(ImportRunError.UnknownDirectory(configuration.UserPath(path)));
            yield break;
        }

        var alreadyScanned = await UnitOfWork.ImportRunRepository.GetAlreadyLinkedDirectoriesForRoot(root, cancellationToken);

        foreach (var directory in fileSystem.Directory.EnumerateDirectories(path, "*", SearchOption.TopDirectoryOnly))
        {
            if (alreadyScanned.Contains(configuration.UserPath(directory))) continue;

            await foreach (var seriesDirectory in FindSeriesDirectories(scan, directory, alreadyScanned, cancellationToken))
            {
                yield return new ImportRunEntry<string>(seriesDirectory);
            }
        }
    }

    /// <summary>
    /// A directory containing files is a series. Without any files, its subdirectories are searched instead
    /// </summary>
    private async IAsyncEnumerable<string> FindSeriesDirectories(ImportRun scan, string path, HashSet<string> alreadyScanned,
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

    protected override ImportRunError ErrorFor(string directory, Exception exception)
    {
        return ImportRunError.FromException(configuration.UserPath(directory), exception);
    }

    protected override ImportRunError FailureFor(string root, Exception exception)
    {
        return ImportRunError.FromException(root, exception);
    }

    protected override Task Process(string root, ImportRun scan, string path, ExternalIdLookup known, CancellationToken cancellationToken)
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
            scan.ImportRunErrors.Add(ImportRunError.MixedContentFormats(configuration.UserPath(path), extensions));
            return Task.CompletedTask;
        }

        var contentFormat = extensions.FirstOrDefault()?.ContentFormatFromFileExt();
        if (contentFormat is null)
        {
            Logger.LogWarning("Directory {Path} contains files with unknown content format", path);
            scan.ImportRunErrors.Add(ImportRunError.FailedToParseContentFormat(configuration.UserPath(path), PathHelper.ToRelative(files[0], path)));
            return Task.CompletedTask;
        }

        var onDiskContent = scannerService.ParseContent(files[0], contentFormat.Value);
        if (string.IsNullOrEmpty(onDiskContent.SeriesName))
        {
            Logger.LogWarning("Directory {Path} contains files with unknown series name: {Extension}", path, extensions[0]);
            scan.ImportRunErrors.Add(ImportRunError.FailedToParseSeries(configuration.UserPath(path), PathHelper.ToRelative(files[0], path)));
            return Task.CompletedTask;
        }

        return AddResult(scan, path, files, extensions[0], contentFormat.Value, onDiskContent, known, cancellationToken);
    }

    private async Task AddResult(ImportRun scan, string path, List<string> files, string extension,
        ContentFormat contentFormat, OnDiskContent onDiskContent, ExternalIdLookup known, CancellationToken cancellationToken)
    {
        Logger.LogTrace("Adding directory {Path} to scan. Series: {SeriesName}", path, onDiskContent.SeriesName);
        var userPath = configuration.UserPath(path);
        var (baseDir, directoryName) = PathHelper.SplitLastSegment(userPath);

        var web = onDiskContent.ComicInfo?.Web;

        var result = new ImportCandidate
        {
            ExternalId = userPath,
            BaseDir = baseDir,
            DirectoryName = directoryName,
            Status = ImportCandidateStatus.Queued,
            ParsedSeriesName = onDiskContent.SeriesName,
            ParsedHardcoverId = ExternalIdParser.GetHardcoverSeriesId(web),
            ParsedMangaBakaId = ExternalIdParser.GetMangaBakaId(web),
            Files = files.Select(configuration.UserPath).ToList(),
        };

        result.Metadata.SetKey(ImportCandidateKeys.ContentFormat, contentFormat);
        result.Metadata.SetKey(ImportCandidateKeys.Format, extension == ".epub" ? Format.Epub : Format.Archive);

        result.ParsedMangaBakaId = await ResolveMangaBakaId(result.ParsedMangaBakaId,
            ExternalIdParser.GetAniListId(web), ExternalIdParser.GetMalId(web), cancellationToken);

        result.MatchConfidence = ConfidenceOf(result);

        SkipIfMonitored(result, known);

        scan.Results.Add(result);
    }
}
