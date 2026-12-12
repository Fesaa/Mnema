using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Abstractions;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Mnema.API.Content.Scanning;
using Mnema.API.Data;
using Mnema.API.Metadata;
using Mnema.API.Metrics;
using Mnema.API.Monitoring;
using Mnema.API.Notifications;
using Mnema.Common;
using Mnema.Common.Exceptions;
using Mnema.Common.Extensions;
using Mnema.Common.Helpers;
using Mnema.Integrations.Kavita.Client.Models;
using Mnema.Models.DTOs.UI;
using Mnema.Models.Entities.Content;
using Mnema.Models.Entities.Scanner;
using Mnema.Models.Enums;
using Mnema.Models.Internal;

namespace Mnema.Integrations.Kavita;

public class KavitaImportService(
    ILogger<KavitaImportService> logger,
    IUnitOfWork unitOfWork,
    IKavitaApiClientFactory clientFactory,
    IMangabakaMetadataService mangabakaMetadataService,
    IMessageService messageService,
    ApplicationConfiguration configuration,
    ImportMetrics importMetrics,
    IFileSystem fileSystem
) : IImportService
{
    public static readonly IMetadataKey<List<int>> Libraries = MetadataKeys.Ints(nameof(Libraries));
    public static readonly IMetadataKey<bool> ExcludeCompleted = MetadataKeys.Bool(nameof(ExcludeCompleted));
    public static readonly IMetadataKey<bool> ConfidentTitleMatches =  MetadataKeys.Bool(nameof(ConfidentTitleMatches));

    // Stored on every result, for creating the monitored series from it later
    public static readonly IMetadataKey<int> LibraryId = MetadataKeys.Int(nameof(LibraryId));
    public static readonly IMetadataKey<string> LibraryName = MetadataKeys.String(nameof(LibraryName));
    public static readonly IMetadataKey<KavitaLibraryType> LibraryType = MetadataKeys.Enum<KavitaLibraryType>(nameof(LibraryType));
    public static readonly IMetadataKey<string?> FolderPath = MetadataKeys.OptionalString(nameof(FolderPath));

    private const int CommitEvery = 25;

    public async Task<FormDefinition> GetImportForm(CancellationToken cancellationToken)
    {
        var client = await clientFactory.Create(cancellationToken)
                     ?? throw new BadRequestException("Kavita has not been configured");

        var libraries = await client.GetLibrariesAsync(cancellationToken);

        return new FormDefinition
        {
            Key = "import.integration.kavita",
            Controls =
            [
                new MultiSelectFieldDefinition<int>(FieldValueType.Integer)
                {
                    Key = Libraries.Key,
                    Validators = FormValidatorsBuilder.Required,
                    Options = libraries
                        .Where(l => l.Id.HasValue)
                        .OrderBy(l => l.Name, StringComparer.OrdinalIgnoreCase)
                        .Select(l => new SelectOption<int>(l.Name ?? $"Library {l.Id}", l.Id!.Value) { Literal = true })
                        .ToList(),
                },
                new SwitchFieldDefinition
                {
                    Key = ExcludeCompleted.Key,
                },
                new SwitchFieldDefinition
                {
                    Key = ConfidentTitleMatches.Key,
                },
            ],
        };
    }

    public async Task Validate(MetadataBag metadata, CancellationToken cancellationToken)
    {
        await LoadLibraries(metadata, cancellationToken);
    }

    private async Task<(Integration Integration, IKavitaApiClient Client, Dictionary<int, LibraryDto> Libraries)> LoadLibraries(
        MetadataBag metadata, CancellationToken cancellationToken)
    {
        var integration = await unitOfWork.IntegrationRepository.GetIntegrationAsync(IntegrationType.Kavita, cancellationToken);
        var client = await clientFactory.Create(cancellationToken);
        if (integration == null || client == null)
            throw new BadRequestException("Kavita has not been configured");

        var libraryIds = metadata.GetKey(Libraries);
        if (libraryIds.Count == 0)
            throw new BadRequestException("Select at least one library to import");

        var libraries = (await client.GetLibrariesAsync(cancellationToken))
            .Where(l => l.Id.HasValue)
            .ToDictionary(l => l.Id!.Value);

        var unknown = libraryIds.Where(id => !libraries.ContainsKey(id)).ToList();
        if (unknown.Count > 0)
            throw new BadRequestException($"Unknown Kavita libraries: {string.Join(", ", unknown)}");

        return (integration, client, libraries);
    }

    public async Task Import(MetadataBag metadata, CancellationToken cancellationToken)
    {
        var (integration, client, libraries) = await LoadLibraries(metadata, cancellationToken);

        if (await unitOfWork.ImportScanRepository.HasNonFinishedScan(integration.Id, cancellationToken))
        {
            logger.LogWarning("Import already in progress for Kavita. Not processing further");
            return;
        }

        var scan = new ImportScan
        {
            Source = ImportScanSource.Integration,
            IntegrationId = integration.Id,
            Metadata = metadata,
            Status = ImportScanStatus.Started,
            Results = [],
            ImportErrors = [],
            StartedUtc = DateTime.UtcNow,
        };

        unitOfWork.ImportScanRepository.Add(scan);
        await unitOfWork.CommitAsync(cancellationToken);
        await messageService.ScanUpdated(scan.Id, scan.Status);

        var started = Stopwatch.GetTimestamp();

        try
        {
            var known = await unitOfWork.MonitoredSeriesRepository.GetExternalIdLookup(cancellationToken);

            await ImportSeries(client, scan, libraries, metadata, known, cancellationToken);

            scan.Status = ImportScanStatus.Finished;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Kavita import failed");
            scan.ImportErrors.Add(ImportError.IntegrationFailure("Kavita", ex));
            scan.Status = ImportScanStatus.Failed;
        }
        finally
        {
            scan.FinishedUtc = DateTime.UtcNow;

            try
            {
                await unitOfWork.CommitAsync(CancellationToken.None);
            }
            catch (Exception ex)
            {
                // Ensure the scan is still marked as failed
                logger.LogError(ex, "Failed to save the final state of the Kavita import scan");
                await unitOfWork.ImportScanRepository.MarkFailed(scan.Id, CancellationToken.None);
            }

            importMetrics.RecordScan(scan, Stopwatch.GetElapsedTime(started));

            await messageService.ScanUpdated(scan.Id, scan.Status);
        }
    }

    private async Task ImportSeries(IKavitaApiClient client, ImportScan scan, IReadOnlyDictionary<int, LibraryDto> libraries,
        MetadataBag scanMetadata, ExternalIdLookup known, CancellationToken ct)
    {
        var idx = 0;
        var libraryIds = scanMetadata.GetKey(Libraries);

        await foreach (var page in client.GetAllSeriesAsync(libraryIds, scanMetadata.GetKey(ExcludeCompleted), ct))
        {
            if (page.CurrentPage == 1)
            {
                scan.Metadata.SetKey(ImportScanKeys.TotalSeries, page.TotalCount);
                await unitOfWork.CommitAsync(ct);
                await messageService.ScanUpdated(scan.Id, scan.Status, 0, page.TotalCount);
            }

            foreach (var series in page.Items)
            {
                ct.ThrowIfCancellationRequested();

                var reference = $"{series.Id} ({series.Name})";

                try
                {
                    if (series.LibraryId is not { } libraryId || !libraries.TryGetValue(libraryId, out var library))
                    {
                        throw new BadRequestException("Kavita returned a series of a library that was not selected");
                    }

                    var mappings = client.Metadata.GetKey(KavitaConfigurationProvider.PathMappings);

                    var result = await CreateResult(series, library, known, scanMetadata, mappings, ct);
                    if (result != null)
                    {
                        scan.Results.Add(result);
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(ex, "Failed to import Kavita series {Series}", reference);
                    scan.ImportErrors.Add(ImportError.IntegrationFailure(reference, ex));
                }

                if (++idx % CommitEvery == 0)
                {
                    await unitOfWork.CommitAsync(ct);
                    await messageService.ScanUpdated(scan.Id, scan.Status, scan.Results.Count + scan.ImportErrors.Count, page.TotalCount);
                }
            }
        }

        await unitOfWork.CommitAsync(ct);
    }

    private async Task<ImportScanResult?> CreateResult(SeriesDto series, LibraryDto library, ExternalIdLookup known,
        MetadataBag scanMetadata, IReadOnlyList<KavitaPathMapping> mappings, CancellationToken ct)
    {
        if (!series.Id.HasValue)
        {
            logger.LogWarning("Kavita returned a series without id in library {Library}, ignoring", library.Name);
            return null;
        }

        var name = new[] { series.Name, series.LocalizedName, series.OriginalName }
            .FirstOrDefault(n => !string.IsNullOrWhiteSpace(n)) ?? $"Kavita series {series.Id}";

        var mangaBakaId = series.MangaBakaId ?? 0;
        var hardcoverId = series.HardcoverId ?? 0;

        if (mangaBakaId <= 0 && (series.AniListId > 0 || series.MalId > 0))
        {
            var found = await mangabakaMetadataService.FindMangabakaSeries(
                series.AniListId > 0 ? series.AniListId : null,
                series.MalId > 0 ? series.MalId.ToString() : null, ct);

            if (found != null) mangaBakaId = found.Value;
        }

        var folder = series.FolderPath ?? series.LowestFolderPath;
        var (baseDir, directoryName) = string.IsNullOrWhiteSpace(folder)
            ? (string.Empty, string.Empty)
            : PathHelper.SplitLastSegment(ToUserPath(folder, mappings));

        var confidence = mangaBakaId > 0 || hardcoverId > 0 ? ImportMatchConfidence.Exact : ImportMatchConfidence.None;
        if (confidence == ImportMatchConfidence.None)
        {
            var guess = await GuessMangaBakaId(series, library, ct);
            if (guess != null)
            {
                mangaBakaId = guess.Value;
                confidence = scanMetadata.GetKey(ConfidentTitleMatches) ? ImportMatchConfidence.Exact : ImportMatchConfidence.Guessed;
            }
        }

        var result = new ImportScanResult
        {
            ExternalId = series.Id.Value.ToString(),
            Status = ImportResultStatus.Queued,
            MatchConfidence = confidence,
            BaseDir = baseDir,
            DirectoryName = directoryName,
            ParsedSeriesName = name,
            ParsedHardcoverId = hardcoverId,
            ParsedMangaBakaId = mangaBakaId,
            Files = [],
        };

        result.Metadata.SetKey(LibraryId, library.Id!.Value);
        result.Metadata.SetKey(LibraryName, library.Name ?? string.Empty);
        if (library.Type.HasValue) result.Metadata.SetKey(LibraryType, (KavitaLibraryType) library.Type.Value);
        result.Metadata.SetKey(FolderPath, folder);

        var (contentFormat, format) = FormatsOf(library);
        result.Metadata.SetKey(ImportResultKeys.ContentFormat, contentFormat);
        result.Metadata.SetKey(ImportResultKeys.Format, format);

        if (mangaBakaId > 0 && known.MangaBaka.TryGetValue(mangaBakaId, out var byMangaBaka))
        {
            result.Status = ImportResultStatus.Skipped;
            result.MonitoredSeriesId = byMangaBaka;
        }
        else if (hardcoverId > 0 && known.Hardcover.TryGetValue(hardcoverId, out var byHardcover))
        {
            result.Status = ImportResultStatus.Skipped;
            result.MonitoredSeriesId = byHardcover;
        }
        else if (known.ByTitle.TryGetValue(result.ParsedSeriesName.ToNormalized(), out var byTitle))
        {
            result.Status = ImportResultStatus.Skipped;
            result.MonitoredSeriesId = byTitle;
        }

        // Skipped series cannot be import, so they don't need to be correct. Lets not pollute the errors
        if (result.Status != ImportResultStatus.Skipped)
        {
            VerifySeriesFolder(folder, mappings);
        }

        return result;
    }

    /// <summary>
    /// Makes sure the folder of the series, as Kavita reports it, can be found by Mnema and contains files.
    /// Without this, a missing (or wrong) path mapping would import series pointing at a directory that does not exist
    /// </summary>
    /// <exception cref="BadRequestException">If the folder cannot be found or is empty</exception>
    private void VerifySeriesFolder(string? kavitaFolder, IReadOnlyList<KavitaPathMapping> mappings)
    {
        if (string.IsNullOrWhiteSpace(kavitaFolder))
            throw new BadRequestException("Kavita did not report a folder for this series");

        var mnemaPath = KavitaPathMapper.ToMnema(kavitaFolder, mappings);
        if (!PathHelper.IsRootMode(configuration.BaseDir) && !PathHelper.IsUnder(mnemaPath, configuration.BaseDir))
        {
            throw new BadRequestException(
                $"The folder '{kavitaFolder}' is not inside Mnema's base directory. Check the path mappings of the Kavita integration");
        }

        string fullPath;
        try
        {
            fullPath = configuration.FullPath(configuration.UserPath(mnemaPath));
        }
        catch (ArgumentException ex)
        {
            throw new BadRequestException($"The folder '{kavitaFolder}' is not a valid path: {ex.Message}");
        }

        if (!fileSystem.Directory.Exists(fullPath))
        {
            throw new BadRequestException(
                $"Could not find the folder '{kavitaFolder}' on disk (looked at '{fullPath}'). Check the path mappings of the Kavita integration");
        }

        if (!fileSystem.Directory.EnumerateFiles(fullPath, "*", SearchOption.AllDirectories).Any())
        {
            throw new BadRequestException($"The folder '{kavitaFolder}' (at '{fullPath}') does not contain any files");
        }
    }

    private static (ContentFormat, Format) FormatsOf(LibraryDto library)
    {
        return (KavitaLibraryType?) library.Type switch
        {
            KavitaLibraryType.Comic or KavitaLibraryType.ComicVine => (ContentFormat.Comic, Format.Archive),
            KavitaLibraryType.LightNovel => (ContentFormat.LightNovel, Format.Epub),
            KavitaLibraryType.Book => (ContentFormat.Book, Format.Epub),
            _ => (ContentFormat.Manga, Format.Archive),
        };
    }

    /// <summary>
    /// Series without any id are looked up on MangaBaka by their titles. Only an exact title match counts,
    /// and as it is still a guess the user has to confirm it
    /// </summary>
    private async Task<int?> GuessMangaBakaId(SeriesDto series, LibraryDto library, CancellationToken ct)
    {
        var contentFormat = library.Type switch
        {
            (int) KavitaLibraryType.Book or (int) KavitaLibraryType.LightNovel => ContentFormat.LightNovel,
            not null => ContentFormat.Manga,
            _ => (ContentFormat?) null,
        };

        var titles = new[] { series.Name, series.LocalizedName, series.OriginalName }
            .Where(t => !string.IsNullOrWhiteSpace(t))
            .Select(t => t!)
            .DistinctBy(t => t.ToNormalized());

        foreach (var title in titles)
        {
            var id = await mangabakaMetadataService.FindMangabakaSeriesByTitle(title, contentFormat, ct);
            if (id != null) return id;
        }

        return null;
    }

    /// <summary>
    /// Converts a path as Kavita sees it to a path relative to Mnema's base directory
    /// </summary>
    public string ToUserPath(string kavitaPath, IEnumerable<KavitaPathMapping> mappings)
        => configuration.UserPath(KavitaPathMapper.ToMnema(kavitaPath, mappings));
}
