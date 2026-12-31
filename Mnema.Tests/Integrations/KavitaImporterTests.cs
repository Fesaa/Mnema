using System;
using System.Collections.Generic;
using System.IO.Abstractions.TestingHelpers;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Mnema.API.Data;
using Mnema.API.Metadata;
using Mnema.API.Monitoring;
using Mnema.API.Notifications;
using Mnema.Common;
using Mnema.Common.Exceptions;
using Mnema.Common.Helpers;
using Mnema.Database;
using Mnema.Integrations.Kavita;
using Mnema.Integrations.Kavita.Client;
using Mnema.Models.DTOs.UI;
using Mnema.Models.Entities.Content;
using Mnema.Models.Entities.Scanner;
using Mnema.Models.Enums;
using Mnema.Models.Internal;
using Mnema.Tests.Common;
using NSubstitute;
using Xunit.Abstractions;
using KavitaLibraryType = Mnema.Integrations.Kavita.Client.LibraryType;

namespace Mnema.Tests.Integrations;

public class KavitaImporterTests(ITestOutputHelper testOutputHelper) : DatabaseTests(testOutputHelper)
{
    private readonly IKavitaApiClient _client = Substitute.For<IKavitaApiClient>();
    private readonly IMangabakaMetadataService _mangaBaka = Substitute.For<IMangabakaMetadataService>();
    private readonly IMessageService _messages = Substitute.For<IMessageService>();
    private readonly MockFileSystem _fileSystem = new();
    private ApplicationConfiguration _configuration = new();
    private List<KavitaPathMapping> _mappings = [];

    private async Task<(KavitaImporter Service, IUnitOfWork UnitOfWork, MnemaDataContext Context, Integration Integration)>
        Setup(string baseDir = "", List<KavitaPathMapping>? mappings = null)
    {
        var (unitOfWork, context, _) = await CreateDatabase();

        var integration = new Integration
        {
            Name = "Kavita",
            Type = IntegrationType.Kavita,
            Metadata = new MetadataBag(),
        };
        var clientMetadata = new MetadataBag();
        clientMetadata.SetKey(KavitaConfigurationProvider.PathMappings, mappings ?? []);
        _client.Metadata.Returns(clientMetadata);
        context.Integrations.Add(integration);
        await context.SaveChangesAsync();

        var factory = Substitute.For<IKavitaApiClientFactory>();
        factory.Create(Arg.Any<CancellationToken>()).Returns(_client);

        _client.GetLibrariesAsync(Arg.Any<CancellationToken>()).Returns(new List<LibraryDto>
        {
            new() { Id = 1, Name = "Manga", Type = KavitaLibraryType.Manga },
            new() { Id = 2, Name = "Books", Type = KavitaLibraryType.Book },
        });

        _configuration = new ApplicationConfiguration { BaseDir = baseDir };
        _mappings = mappings ?? [];

        var service = new KavitaImporter(Substitute.For<ILogger<KavitaImporter>>(), unitOfWork, factory,
            _mangaBaka, _messages, _configuration, TestMetrics.Import(), _fileSystem);

        return (service, unitOfWork, context, integration);
    }

    private void CreateFolder(string kavitaFolder)
    {
        var mnemaPath = KavitaPathMapper.ToMnema(kavitaFolder, _mappings);
        var fullPath = _configuration.FullPath(_configuration.UserPath(mnemaPath));
        _fileSystem.AddFile(_fileSystem.Path.Join(fullPath, "Vol. 1.cbz"), new MockFileData("x"));
    }

    private readonly List<SeriesDto> _allSeries = [];

    private void SetSeries(int libraryId, params SeriesDto[] series)
    {
        foreach (var s in series)
        {
            s.LibraryId = libraryId;
            _allSeries.Add(s);

            if (s.FolderPath == null && s.LowestFolderPath == null && !s.Name!.StartsWith("NoFolder"))
                s.FolderPath = $"/default/{s.Name}";

            if (!string.IsNullOrEmpty(s.FolderPath) && !s.FolderPath.Contains("Missing") && !s.FolderPath.Contains("Empty"))
                CreateFolder(s.FolderPath);
        }

        _client.GetAllSeriesAsync(Arg.Any<IReadOnlyCollection<int>>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(call => ToAsync(_allSeries.Where(x => call.Arg<IReadOnlyCollection<int>>().Contains(x.LibraryId)).ToList()));
    }

    private static async IAsyncEnumerable<PagedList<SeriesDto>> ToAsync(IReadOnlyCollection<SeriesDto> series, [EnumeratorCancellation] CancellationToken ct = default)
    {
        yield return new PagedList<SeriesDto>(series, series.Count, 1, Math.Max(series.Count, 1));

        await Task.CompletedTask;
    }

    private static MetadataBag Request(params int[] libraries)
    {
        var bag = new MetadataBag();
        bag.SetKey(KavitaImporter.Libraries, libraries.ToList());
        return bag;
    }

    private static async Task<ImportRun> OnlyScan(MnemaDataContext context)
    {
        context.ChangeTracker.Clear();
        return await context.ImportRuns
            .Include(s => s.Results)
            .Include(s => s.ImportRunErrors)
            .FirstAsync();
    }

    [Fact]
    public async Task GetImportForm_ListsLibrariesAsLiteralOptions()
    {
        var (service, _, _, _) = await Setup();

        var form = await service.GetImportForm(CancellationToken.None);

        var field = Assert.IsType<MultiSelectFieldDefinition<int>>(form.Controls.First(c => c.Key == KavitaImporter.Libraries.Key));
        Assert.Equal([1, 2], field.Options.Select(o => o.Value).Order());
        Assert.All(field.Options, o => Assert.True(o.Literal));
        Assert.Contains(field.Options, o => o.Key == "Manga");
    }

    [Fact]
    public async Task Import_IdsFromKavita_AreExact()
    {
        var (service, _, context, integration) = await Setup();
        SetSeries(1,
            new SeriesDto { Id = 10, Name = "With MangaBaka", MangaBakaId = 5, FolderPath = "/manga/With MangaBaka" },
            new SeriesDto { Id = 11, Name = "With Hardcover", HardcoverId = 7 });

        await service.Import(Request(1), CancellationToken.None);

        var scan = await OnlyScan(context);
        Assert.Equal(ImportSource.Integration, scan.Source);
        Assert.Equal(integration.Id, scan.IntegrationId);
        Assert.Equal(ImportRunStatus.Finished, scan.Status);
        Assert.NotNull(scan.FinishedUtc);
        Assert.Empty(scan.ImportRunErrors);

        Assert.Equal(2, scan.Results.Count);
        Assert.All(scan.Results, r =>
        {
            Assert.Equal(ImportMatchConfidence.Exact, r.MatchConfidence);
            Assert.Equal(ImportCandidateStatus.Queued, r.Status);
        });

        var first = scan.Results.Single(r => r.ExternalId == "10");
        Assert.Equal("With MangaBaka", first.ParsedSeriesName);
        Assert.Equal(5, first.ParsedMangaBakaId);
        Assert.Equal(1, first.Metadata.GetKey(KavitaImporter.LibraryId));
        Assert.Equal("Manga", first.Metadata.GetKey(KavitaImporter.LibraryName));
        Assert.Equal(KavitaLibraryType.Manga, first.Metadata.GetKey(KavitaImporter.LibraryType));

        await _messages.Received(1).ScanUpdated(scan.Id, ImportRunStatus.Finished, null, null);
    }

    [Fact]
    public async Task Import_NoIds_HasNoConfidence()
    {
        var (service, _, context, _) = await Setup();
        SetSeries(1, new SeriesDto { Id = 10, Name = "Unknown" });

        await service.Import(Request(1), CancellationToken.None);

        var result = Assert.Single((await OnlyScan(context)).Results);
        Assert.Equal(ImportMatchConfidence.None, result.MatchConfidence);
        Assert.Equal(ImportCandidateStatus.Queued, result.Status);
        Assert.Equal(0, result.ParsedMangaBakaId);
    }

    [Fact]
    public async Task Import_AniListId_IsResolvedToMangaBaka()
    {
        var (service, _, context, _) = await Setup();
        _mangaBaka.FindMangabakaSeries(42, null, Arg.Any<CancellationToken>()).Returns(99);
        SetSeries(1, new SeriesDto { Id = 10, Name = "From AniList", AniListId = 42 });

        await service.Import(Request(1), CancellationToken.None);

        var result = Assert.Single((await OnlyScan(context)).Results);
        Assert.Equal(99, result.ParsedMangaBakaId);
        Assert.Equal(ImportMatchConfidence.Exact, result.MatchConfidence);
    }

    [Fact]
    public async Task Import_NoIds_TitleMatchIsAGuess()
    {
        var (service, _, context, _) = await Setup();
        _mangaBaka.FindMangabakaSeriesByTitle("Guessable", ContentFormat.Manga, Arg.Any<CancellationToken>()).Returns(77);
        SetSeries(1, new SeriesDto { Id = 10, Name = "Guessable" });

        await service.Import(Request(1), CancellationToken.None);

        var result = Assert.Single((await OnlyScan(context)).Results);
        Assert.Equal(ImportMatchConfidence.Guessed, result.MatchConfidence);
        Assert.Equal(77, result.ParsedMangaBakaId);
        Assert.Equal(ImportCandidateStatus.Queued, result.Status);
    }

    [Fact]
    public async Task Import_NoIds_TriesTheOtherTitlesAndSkipsDuplicates()
    {
        var (service, _, context, _) = await Setup();
        _mangaBaka.FindMangabakaSeriesByTitle("Localized", Arg.Any<ContentFormat?>(), Arg.Any<CancellationToken>()).Returns(78);
        SetSeries(1, new SeriesDto { Id = 10, Name = "Original", LocalizedName = "Localized", OriginalName = "original!" });

        await service.Import(Request(1), CancellationToken.None);

        var result = Assert.Single((await OnlyScan(context)).Results);
        Assert.Equal(78, result.ParsedMangaBakaId);
        await _mangaBaka.Received(1).FindMangabakaSeriesByTitle("Original", Arg.Any<ContentFormat?>(), Arg.Any<CancellationToken>());
        await _mangaBaka.Received(1).FindMangabakaSeriesByTitle("Localized", Arg.Any<ContentFormat?>(), Arg.Any<CancellationToken>());
        await _mangaBaka.DidNotReceive().FindMangabakaSeriesByTitle("original!", Arg.Any<ContentFormat?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Import_Guess_UsesTheLibraryTypeToChooseBetweenFormats()
    {
        var (service, _, _, _) = await Setup();
        SetSeries(2, new SeriesDto { Id = 20, Name = "Novel" });

        await service.Import(Request(2), CancellationToken.None);

        await _mangaBaka.Received(1).FindMangabakaSeriesByTitle("Novel", ContentFormat.Book, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Import_SeriesWithIds_AreNotGuessed()
    {
        var (service, _, _, _) = await Setup();
        SetSeries(1, new SeriesDto { Id = 10, Name = "Has id", HardcoverId = 3 });

        await service.Import(Request(1), CancellationToken.None);

        await _mangaBaka.DidNotReceiveWithAnyArgs().FindMangabakaSeriesByTitle(default!, default, default);
    }

    [Fact]
    public async Task Import_GuessThatIsAlreadyMonitored_IsSkipped()
    {
        var (service, _, context, _) = await Setup();
        var monitored = new MonitoredSeries
        {
            Id = Guid.NewGuid(), Title = "Known", Summary = string.Empty, BaseDir = "/base", Provider = Provider.Nyaa,
            ExternalId = string.Empty, HardcoverId = string.Empty, MangaBakaId = "77", TitleOverride = string.Empty,
        };
        context.MonitoredSeries.Add(monitored);
        await context.SaveChangesAsync();

        _mangaBaka.FindMangabakaSeriesByTitle("Known", Arg.Any<ContentFormat?>(), Arg.Any<CancellationToken>()).Returns(77);
        SetSeries(1, new SeriesDto { Id = 10, Name = "Known" });

        await service.Import(Request(1), CancellationToken.None);

        var result = Assert.Single((await OnlyScan(context)).Results);
        Assert.Equal(ImportCandidateStatus.Skipped, result.Status);
        Assert.Equal(monitored.Id, result.MonitoredSeriesId);
        Assert.Equal(ImportMatchConfidence.Guessed, result.MatchConfidence);
    }

    [Fact]
    public async Task Import_AlreadyMonitored_IsSkipped()
    {
        var (service, _, context, _) = await Setup();
        var monitored = new MonitoredSeries
        {
            Id = Guid.NewGuid(), Title = "Known", Summary = string.Empty, BaseDir = "/base", Provider = Provider.Nyaa,
            ExternalId = string.Empty, HardcoverId = "7", MangaBakaId = "5", TitleOverride = string.Empty,
        };
        context.MonitoredSeries.Add(monitored);
        await context.SaveChangesAsync();

        SetSeries(1,
            new SeriesDto { Id = 10, Name = "By MangaBaka", MangaBakaId = 5 },
            new SeriesDto { Id = 11, Name = "By Hardcover", HardcoverId = 7 },
            new SeriesDto { Id = 12, Name = "New", MangaBakaId = 6 });

        await service.Import(Request(1), CancellationToken.None);

        var results = (await OnlyScan(context)).Results.ToDictionary(r => r.ExternalId);
        Assert.Equal(ImportCandidateStatus.Skipped, results["10"].Status);
        Assert.Equal(monitored.Id, results["10"].MonitoredSeriesId);
        Assert.Equal(ImportCandidateStatus.Skipped, results["11"].Status);
        Assert.Equal(monitored.Id, results["11"].MonitoredSeriesId);
        Assert.Equal(ImportCandidateStatus.Queued, results["12"].Status);
        Assert.Null(results["12"].MonitoredSeriesId);
    }

    [Fact]
    public async Task Import_FolderIsMappedToBaseDirAndDirectoryName()
    {
        var (service, _, context, _) = await Setup(mappings:
        [
            new KavitaPathMapping { Kavita = "/manga", Mnema = "/library/manga" },
        ]);
        SetSeries(1, new SeriesDto { Id = 10, Name = "Mapped", MangaBakaId = 5, FolderPath = "/manga/author/series_other_title" });

        await service.Import(Request(1), CancellationToken.None);

        var result = Assert.Single((await OnlyScan(context)).Results);
        Assert.Equal("/library/manga/author", result.BaseDir);
        Assert.Equal("series_other_title", result.DirectoryName);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task Import_WithoutFolderPath_UsesTheLowestFolderPath(string? folderPath)
    {
        var (service, _, context, _) = await Setup(mappings:
        [
            new KavitaPathMapping { Kavita = "/manga", Mnema = "/library/manga" },
        ]);
        CreateFolder("/manga/author/series");
        SetSeries(1, new SeriesDto { Id = 10, Name = "Lowest", MangaBakaId = 5, LowestFolderPath = "/manga/author/series", FolderPath = folderPath! });

        await service.Import(Request(1), CancellationToken.None);

        var result = Assert.Single((await OnlyScan(context)).Results);
        Assert.Equal("series", result.DirectoryName);
    }

    [Fact]
    public async Task Import_SeriesWithoutFolder_Fails()
    {
        var (service, _, context, _) = await Setup();
        SetSeries(1, new SeriesDto { Id = 10, Name = "NoFolder", MangaBakaId = 5 });

        await service.Import(Request(1), CancellationToken.None);

        var scan = await OnlyScan(context);
        Assert.Empty(scan.Results);
        var error = Assert.Single(scan.ImportRunErrors);
        Assert.Equal(ImportRunErrorType.IntegrationFailure, error.Type);
        Assert.Contains("10", error.Reference);
    }

    [Fact]
    public async Task Import_FolderNotOnDisk_Fails()
    {
        var (service, _, context, _) = await Setup(mappings:
        [
            new KavitaPathMapping { Kavita = "/manga", Mnema = "/library/manga" },
        ]);
        SetSeries(1, new SeriesDto { Id = 10, Name = "Gone", MangaBakaId = 5, FolderPath = "/manga/Missing" });

        await service.Import(Request(1), CancellationToken.None);

        var scan = await OnlyScan(context);
        Assert.Empty(scan.Results);
        var error = Assert.Single(scan.ImportRunErrors);
        Assert.Contains("/library/manga/Missing", error.Message);
    }

    [Fact]
    public async Task Import_UnmappedFolderOutsideBaseDir_Fails()
    {
        var (service, _, context, _) = await Setup("/library", mappings:
        [
            new KavitaPathMapping { Kavita = "/manga", Mnema = "/library/manga" },
        ]);
        // The folder exists in Mnema's file system, but not under the base dir. It must not be used as is
        _fileSystem.AddFile("/comics/Series/Vol. 1.cbz", new MockFileData("x"));
        SetSeries(1, new SeriesDto { Id = 10, Name = "Unmapped", MangaBakaId = 5, FolderPath = "/comics/Series" });

        await service.Import(Request(1), CancellationToken.None);

        var scan = await OnlyScan(context);
        Assert.Empty(scan.Results);
        var error = Assert.Single(scan.ImportRunErrors);
        Assert.Contains("path mappings", error.Message);
    }

    [Fact]
    public async Task Import_EmptyFolder_Fails()
    {
        var (service, _, context, _) = await Setup();
        _fileSystem.AddDirectory("/default/Empty");
        SetSeries(1, new SeriesDto { Id = 10, Name = "Empty", MangaBakaId = 5, FolderPath = "/default/Empty" });

        await service.Import(Request(1), CancellationToken.None);

        var scan = await OnlyScan(context);
        Assert.Empty(scan.Results);
        Assert.Contains("does not contain any files", Assert.Single(scan.ImportRunErrors).Message);
    }

    [Fact]
    public async Task Import_AlreadyMonitoredSeries_DoesNotNeedAFolder()
    {
        var (service, unitOfWork, context, _) = await Setup();
        context.MonitoredSeries.Add(new MonitoredSeries
        {
            Title = "Known", NormalizedTitle = "known", ExternalId = string.Empty, MangaBakaId = "5", HardcoverId = string.Empty,
            BaseDir = "", Summary = "", TitleOverride = "", Metadata = new MetadataBag(),
        });
        await context.SaveChangesAsync();
        SetSeries(1, new SeriesDto { Id = 10, Name = "NoFolder Known", MangaBakaId = 5 });

        await service.Import(Request(1), CancellationToken.None);

        var scan = await OnlyScan(context);
        Assert.Empty(scan.ImportRunErrors);
        Assert.Equal(ImportCandidateStatus.Skipped, Assert.Single(scan.Results).Status);
    }

    [Fact]
    public async Task Import_ReadsEverySelectedLibrary()
    {
        var (service, _, context, _) = await Setup();
        SetSeries(1, new SeriesDto { Id = 10, Name = "A", MangaBakaId = 1 });
        SetSeries(2, new SeriesDto { Id = 20, Name = "B", MangaBakaId = 2 });

        await service.Import(Request(1, 2), CancellationToken.None);

        var results = (await OnlyScan(context)).Results;
        Assert.Equal(["10", "20"], results.Select(r => r.ExternalId).Order());
        Assert.Equal(KavitaLibraryType.Book, results.Single(r => r.ExternalId == "20").Metadata.GetKey(KavitaImporter.LibraryType));
    }

    [Fact]
    public async Task Import_FailingSeries_IsRecordedAsErrorAndOthersContinue()
    {
        var (service, _, context, _) = await Setup();
        _mangaBaka.FindMangabakaSeries(1, null, Arg.Any<CancellationToken>()).Returns<int?>(_ => throw new InvalidOperationException("boom"));
        SetSeries(1,
            new SeriesDto { Id = 10, Name = "Fails", AniListId = 1 },
            new SeriesDto { Id = 11, Name = "Fine", MangaBakaId = 5 });

        await service.Import(Request(1), CancellationToken.None);

        var scan = await OnlyScan(context);
        Assert.Equal(ImportRunStatus.Finished, scan.Status);
        Assert.Equal("11", Assert.Single(scan.Results).ExternalId);

        var error = Assert.Single(scan.ImportRunErrors);
        Assert.Equal(ImportRunErrorType.IntegrationFailure, error.Type);
        Assert.Contains("10", error.Reference);
        Assert.Equal("boom", error.Message);
    }

    [Fact]
    public async Task Import_KavitaDown_FailsTheScan()
    {
        var (service, _, context, _) = await Setup();
        _client.GetAllSeriesAsync(Arg.Any<IReadOnlyCollection<int>>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(_ => Throwing());

        await service.Import(Request(1), CancellationToken.None);

        var scan = await OnlyScan(context);
        Assert.Equal(ImportRunStatus.Failed, scan.Status);
        Assert.Single(scan.ImportRunErrors);
        await _messages.Received(1).ScanUpdated(scan.Id, ImportRunStatus.Failed, null, null);
    }

    private static async IAsyncEnumerable<PagedList<SeriesDto>> Throwing()
    {
        await Task.CompletedTask;
        throw new KavitaApiException("errors.kavita.unreachable");
#pragma warning disable CS0162
        yield break;
#pragma warning restore CS0162
    }

    [Fact]
    public async Task Import_NoLibraries_Throws()
    {
        var (service, _, _, _) = await Setup();

        await Assert.ThrowsAsync<BadRequestException>(() => service.Import(new MetadataBag(), CancellationToken.None));
    }

    [Fact]
    public async Task Import_UnknownLibrary_ThrowsBeforeCreatingAScan()
    {
        var (service, _, context, _) = await Setup();

        await Assert.ThrowsAsync<BadRequestException>(() => service.Import(Request(1, 404), CancellationToken.None));
        Assert.Empty(context.ImportRuns);
    }

    [Fact]
    public async Task Import_ScanAlreadyRunning_DoesNothing()
    {
        var (service, unitOfWork, context, integration) = await Setup();
        unitOfWork.ImportRunRepository.Add(new ImportRun
        {
            Source = ImportSource.Integration,
            IntegrationId = integration.Id,
            Status = ImportRunStatus.Started,
            StartedUtc = DateTime.UtcNow,
            Results = [],
            ImportRunErrors = [],
        });
        await unitOfWork.CommitAsync();

        await service.Import(Request(1), CancellationToken.None);

        Assert.Single(context.ImportRuns);
        await _messages.DidNotReceiveWithAnyArgs().ScanUpdated(default, default, default, default);
    }

    [Theory]
    [InlineData("/manga/series", "", "/library/manga/series")]
    [InlineData("/manga/series/", "", "/library/manga/series")]
    [InlineData("/other/series", "", "/other/series")]
    [InlineData("/manga/series", "/library", "/manga/series")]
    [InlineData("/other/series", "/other", "/series")]
    public async Task ToUserPath_IsRelativeToTheBaseDir(string path, string baseDir, string expected)
    {
        var (service, _, _, _) = await Setup(baseDir);

        var actual = service.ToUserPath(path, [new KavitaPathMapping { Kavita = "/manga", Mnema = "/library/manga" }]);

        Assert.Equal(expected, actual);
    }
}
