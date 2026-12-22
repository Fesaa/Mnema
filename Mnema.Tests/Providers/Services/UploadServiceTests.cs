using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Abstractions.TestingHelpers;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Mnema.API.Connections;
using Mnema.API.Content.Downloads;
using Mnema.API.Content.Releases;
using Mnema.API.Content.Scanning;
using Mnema.API.Data;
using Mnema.API.Metadata;
using Mnema.API.Notifications;
using Mnema.API.Settings;
using Mnema.Common;
using Mnema.Common.Exceptions;
using Mnema.Models.DTOs.Content;
using Mnema.Models.Entities.Content;
using Mnema.Models.Enums;
using Mnema.Models.Publication;
using Mnema.Providers.Managers.Dropped;
using Mnema.Providers.Services;
using Mnema.Services;
using NSubstitute;
using Xunit.Abstractions;

namespace Mnema.Tests.Providers.Services;

public class UploadServiceTests(ITestOutputHelper outputHelper) : DatabaseTests(outputHelper)
{
    private const string DownloadDir = "/downloads";

    private readonly MockFileSystem _fileSystem = new();
    private readonly ParserService _parser = new();
    private readonly IMetadataResolver _metadataResolver = Substitute.For<IMetadataResolver>();
    private readonly IMessageService _messageService = Substitute.For<IMessageService>();

    [Fact]
    public async Task UploadForExternalId_NotStarted_StagesFilesAndReturnsMatches()
    {
        var (unitOfWork, _, _) = await CreateDatabase();
        var service = CreateService(unitOfWork);

        var staged = await service.UploadForExternalId(MetadataProvider.Hardcover, "1", MetadataKind.Series, "Books",
            Files("Series Vol. 2.epub", "random.epub"), start: false, CancellationToken.None);

        Assert.NotNull(staged);
        Assert.Equal(2, staged.Books.Count);

        var matched = staged.Files.Single(f => f.FileName == "Series Vol. 2.epub");
        Assert.Equal("2", matched.VolumeMarker);
        Assert.Equal(1, matched.MatchedBookIndex);
        Assert.Null(staged.Files.Single(f => f.FileName == "random.epub").MatchedBookIndex);

        var droppedContent = await unitOfWork.DroppedContentRepository.GetById(staged.Id);
        Assert.NotNull(droppedContent);
        Assert.True(droppedContent.AwaitingStart);
        Assert.True(_fileSystem.File.Exists($"{DownloadDir}/{staged.Id}/random.epub"));

        // Not shown as content, and not announced
        var content = await new DroppedContentManager(unitOfWork).GetAllContent(Provider.GenericFile);
        Assert.Empty(content);
        await _messageService.DidNotReceiveWithAnyArgs().AddContent(null!);
    }

    [Fact]
    public async Task UploadForExternalId_Started_ReturnsNothing()
    {
        var (unitOfWork, _, _) = await CreateDatabase();
        var service = CreateService(unitOfWork);

        var staged = await service.UploadForExternalId(MetadataProvider.Hardcover, "1", MetadataKind.Series, "Books",
            Files("Series Vol. 1.epub"), start: true, CancellationToken.None);

        Assert.Null(staged);

        var droppedContent = Assert.Single(await unitOfWork.DroppedContentRepository.GetAll());
        Assert.False(droppedContent.AwaitingStart);
        await _messageService.ReceivedWithAnyArgs(1).AddContent(null!);
    }

    [Fact]
    public async Task Start_AppliesMarkersAndStarts()
    {
        var (unitOfWork, _, _) = await CreateDatabase();
        var service = CreateService(unitOfWork);

        var staged = await service.UploadForExternalId(MetadataProvider.Hardcover, "1", MetadataKind.Series, "Books",
            Files("Series Vol. 2.epub", "random.epub"), start: false, CancellationToken.None);

        await service.Start(staged!.Id, [
            new UpdateDownloadFileMarkersDto { Path = "random.epub", VolumeMarker = " 1 ", ChapterMarker = null },
        ], CancellationToken.None);

        var droppedContent = await unitOfWork.DroppedContentRepository.GetById(staged.Id);
        Assert.NotNull(droppedContent);
        Assert.False(droppedContent.AwaitingStart);

        var random = droppedContent.Files.Single(f => f.FileName == "random.epub");
        Assert.Equal("1", random.VolumeMarker);
        Assert.Equal(string.Empty, random.ChapterMarker);

        // Files not sent keep their parsed markers
        Assert.Equal("2", droppedContent.Files.Single(f => f.FileName == "Series Vol. 2.epub").VolumeMarker);

        await _messageService.ReceivedWithAnyArgs(1).AddContent(null!);
        await Assert.ThrowsAsync<BadRequestException>(() => service.Start(staged.Id, [], CancellationToken.None));
    }

    [Fact]
    public async Task Start_UnknownFile_Throws()
    {
        var (unitOfWork, _, _) = await CreateDatabase();
        var service = CreateService(unitOfWork);

        var staged = await service.UploadForExternalId(MetadataProvider.Hardcover, "1", MetadataKind.Series, "Books",
            Files("Series Vol. 1.epub"), start: false, CancellationToken.None);

        await Assert.ThrowsAsync<BadRequestException>(() => service.Start(staged!.Id, [
            new UpdateDownloadFileMarkersDto { Path = "../other.epub", VolumeMarker = "1" },
        ], CancellationToken.None));
    }

    [Fact]
    public async Task Cancel_RemovesStagedUploadAndFiles()
    {
        var (unitOfWork, _, _) = await CreateDatabase();
        var service = CreateService(unitOfWork);

        var staged = await service.UploadForExternalId(MetadataProvider.Hardcover, "1", MetadataKind.Series, "Books",
            Files("Series Vol. 1.epub"), start: false, CancellationToken.None);

        await service.Cancel(staged!.Id, CancellationToken.None);

        Assert.Null(await unitOfWork.DroppedContentRepository.GetById(staged.Id));
        Assert.False(_fileSystem.Directory.Exists($"{DownloadDir}/{staged.Id}"));
    }

    [Fact]
    public async Task Cancel_StartedUpload_DoesNothing()
    {
        var (unitOfWork, _, _) = await CreateDatabase();
        var service = CreateService(unitOfWork);

        await service.UploadForExternalId(MetadataProvider.Hardcover, "1", MetadataKind.Series, "Books",
            Files("Series Vol. 1.epub"), start: true, CancellationToken.None);
        var droppedContent = Assert.Single(await unitOfWork.DroppedContentRepository.GetAll());

        await service.Cancel(droppedContent.Id, CancellationToken.None);

        Assert.NotNull(await unitOfWork.DroppedContentRepository.GetById(droppedContent.Id));
        Assert.True(_fileSystem.File.Exists($"{DownloadDir}/{droppedContent.Id}/Series Vol. 1.epub"));
    }

    [Fact]
    public async Task UploadForMonitoredSeries_ReplacesStagedUpload()
    {
        var (unitOfWork, context, _) = await CreateDatabase();
        var service = CreateService(unitOfWork);

        var monitoredSeries = new MonitoredSeries
        {
            Id = Guid.NewGuid(),
            Title = "Series",
            Summary = string.Empty,
            BaseDir = "/base",
            Provider = Provider.Nyaa,
            ExternalId = string.Empty,
            HardcoverId = "1",
            MangaBakaId = string.Empty,
            TitleOverride = string.Empty,
            ContentFormat = ContentFormat.Book,
        };
        context.MonitoredSeries.Add(monitoredSeries);
        await context.SaveChangesAsync();

        var first = await service.UploadForMonitoredSeries(monitoredSeries.Id, Files("Series Vol. 1.epub"), false,
            CancellationToken.None);
        var second = await service.UploadForMonitoredSeries(monitoredSeries.Id, Files("Series Vol. 2.epub"), false,
            CancellationToken.None);

        Assert.Null(await unitOfWork.DroppedContentRepository.GetById(first!.Id));
        var droppedContent = Assert.Single(await unitOfWork.DroppedContentRepository.GetAll());
        Assert.Equal(second!.Id, droppedContent.Id);
        Assert.Equal("Series Vol. 2.epub", Assert.Single(droppedContent.Files).FileName);

        // A started upload still blocks new ones
        await service.Start(second.Id, [], CancellationToken.None);
        await Assert.ThrowsAsync<BadRequestException>(() => service.UploadForMonitoredSeries(monitoredSeries.Id,
            Files("Series Vol. 1.epub"), false, CancellationToken.None));
    }

    [Fact]
    public async Task UploadForExternalId_Book_UsesBookIdAndMatchesEveryFileToTheBook()
    {
        var (unitOfWork, _, _) = await CreateDatabase();
        var service = CreateService(unitOfWork);
        _metadataResolver.ResolveSeriesAsync(Arg.Any<Provider>(), Arg.Any<MetadataBag>(), Arg.Any<CancellationToken>())
            .Returns(new Series
            {
                Id = "42",
                Title = "Daughter of the Moon",
                Summary = string.Empty,
                Status = PublicationStatus.Completed,
                ContentFormat = ContentFormat.Book,
                Tags = [],
                People = [],
                Links = [],
                Chapters = [Book(string.Empty, "Daughter of the Moon")],
            });

        // The file name says Vol. 5 (its place in a series), which doesn't apply to the standalone book
        var staged = await service.UploadForExternalId(MetadataProvider.Hardcover, "42", MetadataKind.Book, "Books",
            Files("Tales of Inthya Vol. 5.epub"), start: false, CancellationToken.None);

        Assert.NotNull(staged);
        var file = Assert.Single(staged.Files);
        Assert.Equal(string.Empty, file.VolumeMarker);
        Assert.Equal(0, file.MatchedBookIndex);

        await _metadataResolver.Received().ResolveSeriesAsync(Provider.GenericFile,
            Arg.Is<MetadataBag>(m => m.GetKey(RequestConstants.HardcoverBookIdKey) == "42"
                                     && m.GetKey(RequestConstants.HardcoverSeriesIdKey) == null),
            Arg.Any<CancellationToken>());

        var droppedContent = await unitOfWork.DroppedContentRepository.GetById(staged.Id);
        Assert.Equal("Daughter of the Moon", droppedContent!.Title);
    }

    [Fact]
    public async Task UploadForExternalId_MangabakaBook_IsRejected()
    {
        var (unitOfWork, _, _) = await CreateDatabase();
        var service = CreateService(unitOfWork);

        await Assert.ThrowsAsync<BadRequestException>(() => service.UploadForExternalId(MetadataProvider.Mangabaka, "1",
            MetadataKind.Book, "Books", Files("a.epub"), start: false, CancellationToken.None));
    }

    private UploadService CreateService(IUnitOfWork unitOfWork)
    {
        _metadataResolver.ResolveSeriesAsync(Arg.Any<Provider>(), Arg.Any<MetadataBag>(), Arg.Any<CancellationToken>())
            .Returns(new Series
            {
                Id = "1",
                Title = "Series",
                Summary = string.Empty,
                Status = PublicationStatus.Completed,
                ContentFormat = ContentFormat.Book,
                Tags = [],
                People = [],
                Links = [],
                Chapters = [Book("1", "First"), Book("2", "Second")],
            });

        var settingsService = Substitute.For<ISettingsService>();
        settingsService.GetSettingAsync(ServerSettingKeys.DownloadDir, Arg.Any<CancellationToken>())
            .Returns(DownloadDir);

        var scannerService = Substitute.For<IScannerService>();
        scannerService.ParseContent(Arg.Any<string>(), Arg.Any<ContentFormat>()).Returns(ci =>
        {
            var path = ci.ArgAt<string>(0);
            var fileName = Path.GetFileName(path);

            return new OnDiskContent
            {
                Path = path,
                FileName = fileName,
                SeriesName = string.Empty,
                Volume = _parser.EmptyIfLooseLeafVolume(_parser.ParseVolume(fileName, ContentFormat.Book)),
                Chapter = string.Empty,
            };
        });

        return new UploadService(
            Substitute.For<ILogger<UploadService>>(),
            unitOfWork,
            _metadataResolver,
            _messageService,
            Substitute.For<IConnectionService>(),
            scannerService,
            _fileSystem,
            settingsService,
            _parser,
            Substitute.For<IAcquisitionTracker>(),
            Substitute.For<ICleanupService>()
        );
    }

    private static Chapter Book(string volume, string title) => new()
    {
        Id = volume,
        Title = title,
        VolumeMarker = volume,
        ChapterMarker = string.Empty,
    };

    private static List<UploadFile> Files(params string[] names) => names
        .Select(name => new UploadFile(name, 4, new MemoryStream([1, 2, 3, 4])))
        .ToList();
}
