using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Abstractions;
using System.Linq;
using System.Runtime.CompilerServices;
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

public sealed record KavitaScanContext(Integration Integration, IKavitaApiClient Client, IReadOnlyDictionary<int, LibraryDto> Libraries, MetadataBag Metadata);

public class KavitaImporter(
    ILogger<KavitaImporter> logger,
    IUnitOfWork unitOfWork,
    IKavitaApiClientFactory clientFactory,
    IMangabakaMetadataService mangabakaMetadataService,
    IMessageService messageService,
    ApplicationConfiguration configuration,
    ImportMetrics importMetrics,
    IFileSystem fileSystem
) : ImportRunner<SeriesDto, KavitaScanContext>(logger, unitOfWork, messageService, mangabakaMetadataService, importMetrics), IIntegrationImporter
{
    public static readonly IMetadataKey<List<int>> Libraries = MetadataKeys.Ints(nameof(Libraries));
    public static readonly IMetadataKey<bool> ExcludeCompleted = MetadataKeys.Bool(nameof(ExcludeCompleted));
    public static readonly IMetadataKey<bool> ConfidentTitleMatches =  MetadataKeys.Bool(nameof(ConfidentTitleMatches));

    // Stored on every result, for creating the monitored series from it later
    public static readonly IMetadataKey<int> LibraryId = MetadataKeys.Int(nameof(LibraryId));
    public static readonly IMetadataKey<string> LibraryName = MetadataKeys.String(nameof(LibraryName));
    public static readonly IMetadataKey<KavitaLibraryType> LibraryType = MetadataKeys.Enum<KavitaLibraryType>(nameof(LibraryType));
    public static readonly IMetadataKey<string?> FolderPath = MetadataKeys.OptionalString(nameof(FolderPath));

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
        var integration = await UnitOfWork.IntegrationRepository.GetIntegrationAsync(IntegrationType.Kavita, cancellationToken);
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

        await RunScan(new KavitaScanContext(integration, client, libraries, metadata), cancellationToken);
    }

    protected override int CommitEvery => 25;

    protected override Task<bool> HasUnfinishedScan(KavitaScanContext run, CancellationToken cancellationToken)
    {
        return UnitOfWork.ImportRunRepository.HasNonFinishedScan(run.Integration.Id, cancellationToken);
    }

    protected override void ConfigureScan(KavitaScanContext run, ImportRun scan)
    {
        scan.Source = ImportSource.Integration;
        scan.IntegrationId = run.Integration.Id;
        scan.Metadata = run.Metadata;
    }

    protected override async IAsyncEnumerable<ImportRunEntry<SeriesDto>> Enumerate(KavitaScanContext run, ImportRun scan,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var libraryIds = run.Metadata.GetKey(Libraries);

        await foreach (var page in run.Client.GetAllSeriesAsync(libraryIds, run.Metadata.GetKey(ExcludeCompleted), cancellationToken))
        {
            foreach (var series in page.Items)
            {
                yield return new ImportRunEntry<SeriesDto>(series, page.TotalCount);
            }
        }
    }

    protected override ImportRunError ErrorFor(SeriesDto series, Exception exception)
    {
        return ImportRunError.IntegrationFailure($"{series.Id} ({series.Name})", exception);
    }

    protected override ImportRunError FailureFor(KavitaScanContext run, Exception exception)
    {
        return ImportRunError.IntegrationFailure(nameof(IntegrationType.Kavita), exception);
    }

    protected override async Task Process(KavitaScanContext run, ImportRun scan, SeriesDto series, ExternalIdLookup known, CancellationToken cancellationToken)
    {
        if (series.LibraryId is not { } libraryId || !run.Libraries.TryGetValue(libraryId, out var library))
        {
            throw new BadRequestException("Kavita returned a series of a library that was not selected");
        }

        var mappings = run.Client.Metadata.GetKey(KavitaConfigurationProvider.PathMappings);

        var result = await CreateResult(series, library, known, run.Metadata, mappings, cancellationToken);
        if (result is not null)
        {
            scan.Results.Add(result);
        }
    }

    private async Task<ImportCandidate?> CreateResult(SeriesDto series, LibraryDto library, ExternalIdLookup known,
        MetadataBag scanMetadata, IReadOnlyList<KavitaPathMapping> mappings, CancellationToken ct)
    {
        if (!series.Id.HasValue)
        {
            Logger.LogWarning("Kavita returned a series without id in library {Library}, ignoring", library.Name);
            return null;
        }

        var name = new[] { series.Name, series.LocalizedName, series.OriginalName }
            .FirstOrDefault(n => !string.IsNullOrWhiteSpace(n)) ?? $"Kavita series {series.Id}";

        var mangaBakaId = series.MangaBakaId ?? 0;
        var hardcoverId = series.HardcoverId ?? 0;

        if (mangaBakaId <= 0 && (series.AniListId > 0 || series.MalId > 0))
        {
            mangaBakaId = await ResolveMangaBakaId(mangaBakaId,
                series.AniListId > 0 ? series.AniListId : null,
                series.MalId > 0 ? series.MalId.ToString() : null, ct);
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

        var result = new ImportCandidate
        {
            ExternalId = series.Id.Value.ToString(),
            Status = ImportCandidateStatus.Queued,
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
        result.Metadata.SetKey(ImportCandidateKeys.ContentFormat, contentFormat);
        result.Metadata.SetKey(ImportCandidateKeys.Format, format);

        SkipIfMonitored(result, known);

        // Skipped series cannot be import, so they don't need to be correct. Lets not pollute the errors
        if (result.Status != ImportCandidateStatus.Skipped)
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
            (int) KavitaLibraryType.Book => ContentFormat.Book,
            (int) KavitaLibraryType.Comic => ContentFormat.Comic,
            (int) KavitaLibraryType.LightNovel => ContentFormat.LightNovel,
            (int) KavitaLibraryType.ComicVine => ContentFormat.Comic,
            not null => ContentFormat.Manga,
            _ => (ContentFormat?) null,
        };

        var titles = new[] { series.Name, series.LocalizedName, series.OriginalName }
            .Where(t => !string.IsNullOrWhiteSpace(t))
            .Select(t => t!)
            .DistinctBy(t => t.ToNormalized());

        foreach (var title in titles)
        {
            var id = await MangaBakaMetadataService.FindMangabakaSeriesByTitle(title, contentFormat, ct);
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
