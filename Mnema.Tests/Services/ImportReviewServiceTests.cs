using Microsoft.EntityFrameworkCore;
using Mnema.Tests.Common;
using Mnema.Models.DTOs.Scanner;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Mnema.API.Content.Scanning;
using Mnema.API.Data;
using Mnema.API.Monitoring;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Mnema.Common;
using Mnema.Common.Exceptions;
using Mnema.Database;
using Mnema.Models.DTOs.Content;
using Mnema.Models.Entities.Content;
using Mnema.Models.Entities.Scanner;
using Mnema.Models.Enums;
using Mnema.Services;
using NSubstitute;
using Xunit.Abstractions;

namespace Mnema.Tests.Services;

public class ImportReviewServiceTests(ITestOutputHelper testOutputHelper) : DatabaseTests(testOutputHelper)
{
    private static async Task<ImportCandidate> AddResult(IUnitOfWork unitOfWork, string name, string baseDir,
        string directoryName, ImportCandidateStatus status = ImportCandidateStatus.Queued, int mangaBakaId = 1)
    {
        var scan = new ImportRun
        {
            Source = ImportSource.Directory,
            RootDir = "root",
            Status = ImportRunStatus.Finished,
            Results = [],
            ImportRunErrors = [],
        };

        var result = new ImportCandidate
        {
            ExternalId = $"{baseDir}/{directoryName}",
            BaseDir = baseDir,
            DirectoryName = directoryName,
            Status = status,
            ParsedSeriesName = name,
            ParsedHardcoverId = 0,
            ParsedMangaBakaId = mangaBakaId,
            Files = [],
        };
        scan.Results.Add(result);

        unitOfWork.ImportRunRepository.Add(scan);
        await unitOfWork.CommitAsync();

        return result;
    }

    private static (ImportReviewService, IMonitoredSeriesService) CreateService(IUnitOfWork unitOfWork, MnemaDataContext context)
    {
        // The result links to the created series
        var series = new MonitoredSeries
        {
            Id = Guid.NewGuid(),
            Title = "created",
            Summary = string.Empty,
            BaseDir = "/base",
            Provider = Provider.Nyaa,
            ExternalId = string.Empty,
            HardcoverId = string.Empty,
            MangaBakaId = string.Empty,
            TitleOverride = string.Empty,
        };
        context.MonitoredSeries.Add(series);
        context.SaveChanges();

        var monitoredSeriesService = Substitute.For<IMonitoredSeriesService>();
        monitoredSeriesService
            .CreateMonitoredSeries(Arg.Any<IReadOnlyList<CreateOrUpdateMonitoredSeriesDto>>(), Arg.Any<CancellationToken>())
            .Returns(call => call.Arg<IReadOnlyList<CreateOrUpdateMonitoredSeriesDto>>().Select(_ => CreateMonitoredSeriesResult.Created(series.Id)).ToList());

        return (new ImportReviewService(Substitute.For<ILogger<ImportReviewService>>(), unitOfWork, monitoredSeriesService,
            TestMetrics.Import()), monitoredSeriesService);
    }

    private static CreateOrUpdateMonitoredSeriesDto Created(IMonitoredSeriesService service)
    {
        var call = Assert.Single(service.ReceivedCalls());
        return Assert.Single((IReadOnlyList<CreateOrUpdateMonitoredSeriesDto>)call.GetArguments()[0]!);
    }

    [Fact]
    public async Task AutoAccept_DirectoryNamedAfterSeries_HasNoOverwrite()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (service, monitoredSeriesService) = CreateService(unitOfWork, context);
        var result = await AddResult(unitOfWork, "My Series", "book/author", "My Series");

        await service.AutoAcceptImport(result.Id, CancellationToken.None);

        var dto = Created(monitoredSeriesService);
        Assert.Equal("book/author", dto.BaseDir);
        Assert.False(dto.Metadata.HasKey(RequestConstants.DirectoryOverwrite));
    }

    [Fact]
    public async Task AutoAccept_DirectoryNamedDifferently_KeepsDirectoryAsOverwrite()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (service, monitoredSeriesService) = CreateService(unitOfWork, context);
        var result = await AddResult(unitOfWork, "My Series", "book/author", "series_other_title");

        await service.AutoAcceptImport(result.Id, CancellationToken.None);

        var dto = Created(monitoredSeriesService);
        Assert.Equal("book/author", dto.BaseDir);
        Assert.Equal("series_other_title", dto.Metadata.GetKey(RequestConstants.DirectoryOverwrite));

        var stored = await unitOfWork.ImportRunRepository.GetImportCandidate(result.Id, CancellationToken.None);
        Assert.Equal(ImportCandidateStatus.Imported, stored!.Status);
    }

    [Fact]
    public async Task UpdateImport_SetsMatchConfidenceFromIds()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (service, _) = CreateService(unitOfWork, context);
        var result = await AddResult(unitOfWork, "My Series", "book", "My Series", mangaBakaId: 0);

        await service.UpdateImport(result.Id, new Mnema.Models.DTOs.Scanner.UpdateImportCandidateDto
        {
            ParsedSeriesName = "My Series",
            ParsedHardcoverId = 0,
            ParsedMangaBakaId = 5,
        }, CancellationToken.None);

        var stored = await unitOfWork.ImportRunRepository.GetImportCandidate(result.Id, CancellationToken.None);
        Assert.Equal(ImportMatchConfidence.Exact, stored!.MatchConfidence);

        await service.UpdateImport(result.Id, new Mnema.Models.DTOs.Scanner.UpdateImportCandidateDto
        {
            ParsedSeriesName = "My Series",
            ParsedHardcoverId = 0,
            ParsedMangaBakaId = 0,
        }, CancellationToken.None);

        stored = await unitOfWork.ImportRunRepository.GetImportCandidate(result.Id, CancellationToken.None);
        Assert.Equal(ImportMatchConfidence.None, stored!.MatchConfidence);
    }

    [Fact]
    public async Task ShallowScan_CountsPerStatus()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var queued = await AddResult(unitOfWork, "A", "b", "A");
        var scanId = queued.ImportRunId;

        context.ImportCandidates.AddRange(
            NewResult(scanId, "B", ImportCandidateStatus.Skipped),
            NewResult(scanId, "C", ImportCandidateStatus.Skipped),
            NewResult(scanId, "D", ImportCandidateStatus.Imported));
        await context.SaveChangesAsync();

        var shallow = await unitOfWork.ImportRunRepository.GetShallowScan(scanId, CancellationToken.None);

        Assert.NotNull(shallow);
        Assert.Equal(4, shallow.ResultCount);
        Assert.Equal(1, shallow.QueuedCount);
        Assert.Equal(2, shallow.SkippedCount);
        Assert.Equal(1, shallow.ImportedCount);
        Assert.Equal(ImportSource.Directory, shallow.Source);
    }

    private static ImportCandidate NewResult(Guid scanId, string name, ImportCandidateStatus status) => new()
    {
        ImportRunId = scanId,
        ExternalId = name,
        Status = status,
        ParsedSeriesName = name,
        ParsedHardcoverId = 0,
        ParsedMangaBakaId = 0,
        Files = new List<string>(),
    };

    private static ImportCandidate Pending(string name, string directoryName = "dir",
        ImportCandidateStatus status = ImportCandidateStatus.Queued, ImportMatchConfidence confidence = ImportMatchConfidence.Exact) => new()
    {
        ExternalId = name,
        BaseDir = "book",
        DirectoryName = directoryName,
        Status = status,
        MatchConfidence = confidence,
        ParsedSeriesName = name,
        ParsedHardcoverId = 0,
        ParsedMangaBakaId = confidence == ImportMatchConfidence.None ? 0 : 1,
        Files = [],
    };

    private static async Task<ImportRun> AddScan(IUnitOfWork unitOfWork, params ImportCandidate[] results)
    {
        var scan = new ImportRun
        {
            Source = ImportSource.Integration,
            Status = ImportRunStatus.Finished,
            Results = results.ToList(),
            ImportRunErrors = [],
        };

        unitOfWork.ImportRunRepository.Add(scan);
        await unitOfWork.CommitAsync();

        return scan;
    }

    [Fact]
    public async Task AutoAccept_UsesFormatsOfTheResult()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (service, monitoredSeriesService) = CreateService(unitOfWork, context);
        var pending = Pending("Novel");
        pending.Metadata.SetKey(ImportCandidateKeys.ContentFormat, ContentFormat.LightNovel);
        pending.Metadata.SetKey(ImportCandidateKeys.Format, Format.Epub);
        await AddScan(unitOfWork, pending);

        await service.AutoAcceptImport(pending.Id, CancellationToken.None);

        var dto = Created(monitoredSeriesService);
        Assert.Equal(ContentFormat.LightNovel, dto.ContentFormat);
        Assert.Equal(Format.Epub, dto.Format);
    }

    [Fact]
    public async Task AutoAccept_DefaultsToMangaArchives()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (service, monitoredSeriesService) = CreateService(unitOfWork, context);
        var pending = Pending("Plain");
        await AddScan(unitOfWork, pending);

        await service.AutoAcceptImport(pending.Id, CancellationToken.None);

        var dto = Created(monitoredSeriesService);
        Assert.Equal(ContentFormat.Manga, dto.ContentFormat);
        Assert.Equal(Format.Archive, dto.Format);
    }

    [Fact]
    public async Task AutoAccept_UnknownDirectory_IsRefused()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (service, monitoredSeriesService) = CreateService(unitOfWork, context);
        var pending = Pending("Nowhere", directoryName: "");
        await AddScan(unitOfWork, pending);

        var outcome = await service.AutoAcceptImport(pending.Id, CancellationToken.None);

        Assert.Equal(ImportFailureReason.UnknownDirectory, outcome.FailureReason);
        Assert.Empty(monitoredSeriesService.ReceivedCalls());
        await AssertTainted(context, pending.Id, ImportFailureReason.UnknownDirectory);
    }

    private static async Task AssertTainted(MnemaDataContext context, Guid id, ImportFailureReason? reason)
    {
        context.ChangeTracker.Clear();
        var stored = await context.ImportCandidates.SingleAsync(c => c.Id == id);
        Assert.Equal(reason, stored.FailureReason);
    }

    [Theory]
    [InlineData(ImportCandidateStatus.Imported)]
    [InlineData(ImportCandidateStatus.Skipped)]
    public async Task AutoAccept_AlreadyHandled_IsRefused(ImportCandidateStatus status)
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (service, monitoredSeriesService) = CreateService(unitOfWork, context);
        var handled = Pending("Done", status: status);
        await AddScan(unitOfWork, handled);

        var outcome = await service.AutoAcceptImport(handled.Id, CancellationToken.None);

        Assert.Equal(ImportFailureReason.AlreadyHandled, outcome.FailureReason);
        Assert.Empty(monitoredSeriesService.ReceivedCalls());
        await AssertTainted(context, handled.Id, null);
    }

    [Fact]
    public async Task Skipped_CannotBeAcceptedUpdatedRejectedOrSkipped()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (service, monitoredSeriesService) = CreateService(unitOfWork, context);
        var skipped = Pending("Skipped", status: ImportCandidateStatus.Skipped);
        await AddScan(unitOfWork, skipped);

        var accepted = await service.AcceptImport(skipped.Id,
            new CreateOrUpdateMonitoredSeriesDto { Title = "Skipped", BaseDir = "" }, CancellationToken.None);
        Assert.Equal(ImportFailureReason.AlreadyHandled, accepted.FailureReason);
        await Assert.ThrowsAsync<BadRequestException>(() => service.UpdateImport(skipped.Id,
            new UpdateImportCandidateDto { ParsedSeriesName = "Other", ParsedHardcoverId = 1, ParsedMangaBakaId = 1 }, CancellationToken.None));
        // Rejecting and restoring would otherwise be a way around it
        await Assert.ThrowsAsync<BadRequestException>(() => service.RejectImport(skipped.Id, CancellationToken.None));
        await Assert.ThrowsAsync<BadRequestException>(() => service.RestoreImport(skipped.Id, CancellationToken.None));

        Assert.Empty(monitoredSeriesService.ReceivedCalls());
        context.ChangeTracker.Clear();
        var stored = context.ImportCandidates.Single(r => r.Id == skipped.Id);
        Assert.Equal(ImportCandidateStatus.Skipped, stored.Status);
        Assert.Equal("Skipped", stored.ParsedSeriesName);
    }

    [Fact]
    public async Task AutoAcceptExact_ImportsOnlyExactQueuedResults()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (service, _) = CreateService(unitOfWork, context);
        var exact = Pending("Exact");
        var guessed = Pending("Guessed", confidence: ImportMatchConfidence.Guessed);
        var none = Pending("None", confidence: ImportMatchConfidence.None);
        var skipped = Pending("Skipped", status: ImportCandidateStatus.Skipped);
        var rejected = Pending("Rejected", status: ImportCandidateStatus.Rejected);
        var noDirectory = Pending("NoDirectory", directoryName: "");
        var scan = await AddScan(unitOfWork, exact, guessed, none, skipped, rejected, noDirectory);

        var outcome = await service.AutoAcceptExactImports(scan.Id, CancellationToken.None);

        Assert.Equal(1, outcome.Succeeded);
        Assert.Equal(1, outcome.Failed);
        Assert.Equal(ImportFailureReason.UnknownDirectory, Assert.Single(outcome.Failures).FailureReason);

        context.ChangeTracker.Clear();
        var statuses = context.ImportCandidates.ToDictionary(r => r.ParsedSeriesName, r => r.Status);
        Assert.Equal(ImportCandidateStatus.Imported, statuses["Exact"]);
        Assert.Equal(ImportCandidateStatus.Queued, statuses["Guessed"]);
        Assert.Equal(ImportCandidateStatus.Queued, statuses["None"]);
        Assert.Equal(ImportCandidateStatus.Skipped, statuses["Skipped"]);
        Assert.Equal(ImportCandidateStatus.Rejected, statuses["Rejected"]);
        Assert.Equal(ImportCandidateStatus.Queued, statuses["NoDirectory"]);
        await AssertTainted(context, noDirectory.Id, ImportFailureReason.UnknownDirectory);
        await AssertTainted(context, exact.Id, null);
    }

    [Fact]
    public async Task RejectImports_RejectsWhatItCanAndCountsTheRest()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (service, _) = CreateService(unitOfWork, context);
        var first = Pending("First");
        var second = Pending("Second");
        var skipped = Pending("Skipped", status: ImportCandidateStatus.Skipped);
        await AddScan(unitOfWork, first, second, skipped);

        var outcome = await service.RejectImports([first.Id, second.Id, skipped.Id, Guid.NewGuid()], CancellationToken.None);

        Assert.Equal((2, 2), (outcome.Succeeded, outcome.Failed));

        context.ChangeTracker.Clear();
        var statuses = context.ImportCandidates.ToDictionary(r => r.ParsedSeriesName, r => r.Status);
        Assert.Equal(ImportCandidateStatus.Rejected, statuses["First"]);
        Assert.Equal(ImportCandidateStatus.Rejected, statuses["Second"]);
        Assert.Equal(ImportCandidateStatus.Skipped, statuses["Skipped"]);
    }

    [Fact]
    public async Task AutoAcceptImports_OnlyImportsTheGivenResultsThatCanBe()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (service, _) = CreateService(unitOfWork, context);
        var exact = Pending("Exact");
        var untouched = Pending("Untouched");
        var none = Pending("None", confidence: ImportMatchConfidence.None);
        await AddScan(unitOfWork, exact, untouched, none);

        var outcome = await service.AutoAcceptImports([exact.Id, none.Id, exact.Id], CancellationToken.None);

        Assert.Equal((1, 1), (outcome.Succeeded, outcome.Failed));
        Assert.Equal(none.Id, Assert.Single(outcome.Failures).Id);
        Assert.Equal(ImportFailureReason.MissingProviderId, outcome.Failures[0].FailureReason);

        context.ChangeTracker.Clear();
        var statuses = context.ImportCandidates.ToDictionary(r => r.ParsedSeriesName, r => r.Status);
        Assert.Equal(ImportCandidateStatus.Imported, statuses["Exact"]);
        Assert.Equal(ImportCandidateStatus.Queued, statuses["Untouched"]);
        Assert.Equal(ImportCandidateStatus.Queued, statuses["None"]);
    }

    [Fact]
    public async Task AutoAcceptExact_ADuplicateDoesNotStopTheOthers()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (service, monitoredSeriesService) = CreateService(unitOfWork, context);
        // The series that is a duplicate is not created, the other one is
        var createdId = context.MonitoredSeries.Single().Id;
        monitoredSeriesService
            .CreateMonitoredSeries(Arg.Any<IReadOnlyList<CreateOrUpdateMonitoredSeriesDto>>(), Arg.Any<CancellationToken>())
            .Returns(call => call.Arg<IReadOnlyList<CreateOrUpdateMonitoredSeriesDto>>()
                .Select(d => d.Title == "Duplicate"
                    ? CreateMonitoredSeriesResult.Failed(CreateMonitoredSeriesFailure.Duplicate)
                    : CreateMonitoredSeriesResult.Created(createdId)).ToList());
        var scan = await AddScan(unitOfWork, Pending("Duplicate"), Pending("Fine"));

        var outcome = await service.AutoAcceptExactImports(scan.Id, CancellationToken.None);

        Assert.Equal((1, 1), (outcome.Succeeded, outcome.Failed));
        Assert.Equal(ImportFailureReason.AlreadyMonitored, Assert.Single(outcome.Failures).FailureReason);
        await AssertTainted(context, outcome.Failures[0].Id, ImportFailureReason.AlreadyMonitored);
    }

    [Fact]
    public async Task TaintedCandidate_IsClearedByUpdateRestoreRejectAndImport()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (service, _) = CreateService(unitOfWork, context);
        var tainted = Pending("Tainted", directoryName: "");
        await AddScan(unitOfWork, tainted);
        await service.AutoAcceptImport(tainted.Id, CancellationToken.None);
        await AssertTainted(context, tainted.Id, ImportFailureReason.UnknownDirectory);

        await service.UpdateImport(tainted.Id, new UpdateImportCandidateDto
        {
            ParsedSeriesName = "Tainted", ParsedHardcoverId = 0, ParsedMangaBakaId = 5,
        }, CancellationToken.None);
        await AssertTainted(context, tainted.Id, null);

        await service.AutoAcceptImport(tainted.Id, CancellationToken.None);
        await AssertTainted(context, tainted.Id, ImportFailureReason.UnknownDirectory);

        await service.RejectImport(tainted.Id, CancellationToken.None);
        await AssertTainted(context, tainted.Id, null);

        await service.RestoreImport(tainted.Id, CancellationToken.None);
        var manual = await service.AcceptImport(tainted.Id,
            new CreateOrUpdateMonitoredSeriesDto { Title = "Tainted", BaseDir = "" }, CancellationToken.None);
        Assert.True(manual.Succeeded);
        await AssertTainted(context, tainted.Id, null);
    }

    [Fact]
    public async Task Import_OfAnUnknownCandidate_ReportsNotFound()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (service, monitoredSeriesService) = CreateService(unitOfWork, context);

        var outcome = await service.AutoAcceptImport(Guid.NewGuid(), CancellationToken.None);

        Assert.Equal(ImportFailureReason.NotFound, outcome.FailureReason);
        Assert.Empty(monitoredSeriesService.ReceivedCalls());
    }

    [Fact]
    public async Task Import_InvalidMetadata_TaintsTheCandidate()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var (service, monitoredSeriesService) = CreateService(unitOfWork, context);
        monitoredSeriesService
            .CreateMonitoredSeries(Arg.Any<IReadOnlyList<CreateOrUpdateMonitoredSeriesDto>>(), Arg.Any<CancellationToken>())
            .Returns(_ => [CreateMonitoredSeriesResult.Failed(CreateMonitoredSeriesFailure.InvalidMetadata)]);
        var pending = Pending("Invalid");
        await AddScan(unitOfWork, pending);

        var outcome = await service.AutoAcceptImport(pending.Id, CancellationToken.None);

        Assert.Equal(ImportFailureReason.InvalidMetadata, outcome.FailureReason);
        await AssertTainted(context, pending.Id, ImportFailureReason.InvalidMetadata);
    }

    [Fact]
    public async Task GetResultsPaged_FiltersOnMatchConfidence()
    {
        var (unitOfWork, _, _) = await CreateDatabase();
        var scan = await AddScan(unitOfWork,
            Pending("Exact"),
            Pending("Guessed", confidence: ImportMatchConfidence.Guessed),
            Pending("Guessed too", confidence: ImportMatchConfidence.Guessed));

        var page = await unitOfWork.ImportRunRepository.GetResultsPaged(scan.Id, null, ImportMatchConfidence.Guessed, null,
            new PaginationParams(), CancellationToken.None);

        Assert.Equal(["Guessed", "Guessed too"], page.Items.Select(r => r.ParsedSeriesName).Order());
    }

    [Fact]
    public async Task ShallowScan_ExposesTheIntegrationType()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var integration = new Integration { Name = "K", Type = IntegrationType.Kavita, Metadata = new MetadataBag() };
        context.Integrations.Add(integration);
        await context.SaveChangesAsync();

        var scan = await AddScan(unitOfWork, Pending("Series"));
        scan.IntegrationId = integration.Id;
        await unitOfWork.CommitAsync();

        var dto = await unitOfWork.ImportRunRepository.GetShallowScan(scan.Id, CancellationToken.None);

        Assert.Equal(IntegrationType.Kavita, dto!.IntegrationType);
        Assert.Equal(1, dto.ResultCount);
    }

    [Fact]
    public async Task Results_ExposeTheirMetadata()
    {
        var (unitOfWork, _, _) = await CreateDatabase();
        var pending = Pending("Novel");
        pending.Metadata.SetKey(ImportCandidateKeys.ContentFormat, ContentFormat.LightNovel);
        var scan = await AddScan(unitOfWork, pending);

        var page = await unitOfWork.ImportRunRepository.GetResultsPaged(scan.Id, null, null, null, new PaginationParams(), CancellationToken.None);

        Assert.Equal(ContentFormat.LightNovel, Assert.Single(page.Items).Metadata.GetKey(ImportCandidateKeys.ContentFormat));
    }
}
