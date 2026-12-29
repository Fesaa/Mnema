using System;
using System.Collections.Generic;
using System.IO.Abstractions.TestingHelpers;
using System.Threading;
using System.Threading.Tasks;
using Hangfire;
using Microsoft.Extensions.Logging;
using Mnema.API.Activities;
using Mnema.API.Connections;
using Mnema.API.Content.Downloads;
using Mnema.API.Content.Parsing;
using Mnema.API.Content.Scanning;
using Mnema.API.Data;
using Mnema.API.Metadata;
using Mnema.API.Monitoring;
using Mnema.API.Notifications;
using Mnema.Common;
using Mnema.Integrations.Kavita;
using Mnema.Integrations.Kavita.Client;
using Mnema.Models.Entities;
using Mnema.Models.Entities.Content;
using Mnema.Models.Entities.User;
using Mnema.Models.Internal;
using Mnema.Services;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace Mnema.Tests.Services;

public class MonitoredSeriesKavitaScanTests
{
    private readonly IKavitaApiClientFactory _factory = Substitute.For<IKavitaApiClientFactory>();
    private readonly IKavitaApiClient _client = Substitute.For<IKavitaApiClient>();
    private readonly MetadataBag _kavitaMetadata = new();
    private readonly MockFileSystem _fileSystem = new();
    private readonly MonitoredSeries _series;
    private readonly MonitoredSeriesService _service;

    public MonitoredSeriesKavitaScanTests()
    {
        var chapter = new MonitoredChapter
        {
            Id = Guid.NewGuid(),
            ExternalId = "1",
            Title = string.Empty,
            Summary = string.Empty,
            Volume = string.Empty,
            Chapter = "1",
            FilePath = "/Manga/Series/old name.cbz",
            Status = MonitoredChapterStatus.Available,
        };

        _series = new MonitoredSeries
        {
            Id = Guid.NewGuid(),
            Title = "Series",
            BaseDir = "Manga",
            Chapters = [chapter],
            UnMatchedChapters = [],
        };

        _fileSystem.AddFile("/base/Manga/Series/old name.cbz", new MockFileData("x"));

        _client.Metadata.Returns(_kavitaMetadata);
        _client.AuthenticationAuthKey.Returns("key");
        _factory.Create(Arg.Any<CancellationToken>()).Returns(Task.FromResult<IKavitaApiClient?>(_client));

        var unitOfWork = Substitute.For<IUnitOfWork>();
        unitOfWork.MonitoredSeriesRepository.GetById(Arg.Any<Guid>(), Arg.Any<MonitoredSeriesIncludes>(), Arg.Any<CancellationToken>())
            .Returns(_series);
        unitOfWork.SettingsRepository.GetPreferencesAsync(Arg.Any<CancellationToken>())
            .Returns(new Preferences
            {
                ImageFormat = ImageFormat.Upstream,
                CoverFallbackMethod = CoverFallbackMethod.First,
                BlackListedTags = [],
                WhiteListedTags = [],
                AgeRatingMappings = [],
                MetadataFieldMappings = [],
                #pragma warning disable CS0618
                ConvertToGenreList = [],
                TagMappings = [],
                #pragma warning restore CS0618
                PinSubscriptionTitles = false,
                ForceChapterOneCover = false,
                ImageFallbackStyles = [],
                ChapterFileFormat = INamingService.DefaultChapterFormat,
                OneShotFileFormat = INamingService.DefaultOneShotFormat,
                BookFileFormat = INamingService.DefaultBookFormat,
                LinkFilters = [],
            });

        var parser = new ParserService();
        _service = new MonitoredSeriesService(
            Substitute.For<ILogger<MonitoredSeriesService>>(),
            Substitute.For<IScannerService>(),
            parser,
            Substitute.For<IDownloadService>(),
            Substitute.For<IMetadataResolver>(),
            new ApplicationConfiguration { BaseDir = "/base" },
            unitOfWork,
            Substitute.For<IServiceProvider>(),
            Substitute.For<IMessageService>(),
            Substitute.For<IConnectionService>(),
            Substitute.For<IMetadataService>(),
            new NamingService(Substitute.For<ILogger<NamingService>>(), parser),
            Substitute.For<IChapterCombineService>(),
            _fileSystem,
            _factory,
            Substitute.For<IActivityService>(),
            Substitute.For<IBackgroundJobClient>());
    }

    [Fact]
    public async Task RenameFiles_ScansRenamedDirectory()
    {
        var result = await _service.RenameFiles(_series.Id, ["/Manga/Series/old name.cbz"]);

        Assert.Equal(1, result.Renamed);
        await _client.Received(1).ScanFolderAsync(
            Arg.Is<ScanFolderDto>(d => d.FolderPath == "/base/Manga/Series" && d.ApiKey == "key"),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RenameFiles_UsesPathMappings()
    {
        _kavitaMetadata.SetKey(KavitaConfigurationProvider.PathMappings,
            [new KavitaPathMapping { Kavita = "/manga", Mnema = "/base/Manga" }]);

        await _service.RenameFiles(_series.Id, ["/Manga/Series/old name.cbz"]);

        await _client.Received(1).ScanFolderAsync(
            Arg.Is<ScanFolderDto>(d => d.FolderPath == "/manga/Series"),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RenameFiles_DoesNotScanWhenDisabled()
    {
        _kavitaMetadata.SetKey(KavitaConfigurationProvider.ScanAfterRename, false);

        await _service.RenameFiles(_series.Id, ["/Manga/Series/old name.cbz"]);

        await _client.DidNotReceiveWithAnyArgs().ScanFolderAsync(default!, default);
    }

    [Fact]
    public async Task RenameFiles_DoesNotScanWithoutKavita()
    {
        _factory.Create(Arg.Any<CancellationToken>()).Returns(Task.FromResult<IKavitaApiClient?>(null));

        var result = await _service.RenameFiles(_series.Id, ["/Manga/Series/old name.cbz"]);

        Assert.Equal(1, result.Renamed);
    }

    [Fact]
    public async Task RenameFiles_DoesNotScanWhenNothingRenamed()
    {
        var result = await _service.RenameFiles(_series.Id, ["/Manga/Series/does not exist.cbz"]);

        Assert.Equal(0, result.Renamed);
        await _client.DidNotReceiveWithAnyArgs().ScanFolderAsync(default!, default);
    }

    [Fact]
    public async Task RenameFiles_SucceedsWhenScanFails()
    {
        _client.ScanFolderAsync(Arg.Any<ScanFolderDto>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("boom"));

        var result = await _service.RenameFiles(_series.Id, ["/Manga/Series/old name.cbz"]);

        Assert.Equal(1, result.Renamed);
        Assert.Empty(result.Errors);
    }
}
