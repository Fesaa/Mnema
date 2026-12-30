using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Mnema.API.Content.Parsing;
using Mnema.API.Content.Scanning;
using Mnema.API.Settings;
using Mnema.Common;
using Mnema.Common.Exceptions;
using Mnema.Common.Extensions;
using Mnema.Integrations.QBittorrent;
using Mnema.Models.DTOs.Content;
using Mnema.Models.Entities.Content;
using Mnema.Models.Enums;
using Mnema.Models.Publication;
using Mnema.Providers.Managers.QBit;
using Mnema.Services;
using NSubstitute;

namespace Mnema.Tests.Providers.Managers;

public partial class QBitContentManagerTest
{

    private const string SpiceAndWolfHash = "ac7a2015420a6a2b22677e101adf3be7741d7c44";

    private DownloadRequestDto CreateStartImmediatelyRequest()
    {
        var request = CreateDownloadRequestDto();
        request.StartImmediately = true;
        return request;
    }

    #region Duplicate requests

    [Fact]
    public async Task DownloadTorrent_DuplicatedRequests()
    {
        var (unitOfWork, _, _) = await CreateDatabase();
        var service = CreateServices(unitOfWork);

        unitOfWork.ExternalDownloadRepository.Add(new ExternalDownload
        {
            ExternalId = SpiceAndWolfHash,
            Title = "Spice and Wolf",
            BaseDir = "Manga",
            Provider = Provider.Nyaa,
            State = ContentState.Queued,
            Metadata = new MetadataBag(),
            Files = []
        });

        await unitOfWork.CommitAsync();

        await Assert.ThrowsAsync<MnemaException>(async () => await service.QBitContentManager.Download(CreateDownloadRequestDto()));
    }

    [Fact]
    public async Task DownloadTorrent_DuplicateRequests_AllowGrouped()
    {
        var (unitOfWork, _, _) = await CreateDatabase();
        var service = CreateServices(unitOfWork);

        service.QBitClient.GetTorrentsAsync(Arg.Any<TorrentListQuery>(), Arg.Any<CancellationToken>())
            .Returns([new TorrentInfo() { Hash = SpiceAndWolfHash }]);

        await service.QBitContentManager.Download(CreateDownloadRequestDto(new MetadataBag()
        {
            [RequestConstants.IsGroupedDownload.Key] = ["true"],
            [RequestConstants.HardcoverSeriesIdKey.Key] = ["53521"]
        }));
    }

    #endregion

    #region Downloading - pure methods

    [Fact]
    public void ParseSeriesFiles_GroupedSeriesFilter()
    {
        var metadata = new MetadataBag();
        metadata.SetKey(RequestConstants.IsGroupedDownload, true);

        var request = CreateDownloadRequestDto(metadata);
        HashSet<string> titles = ["Spice and Wolf".ToNormalized(), "Ookami to Koushinryou".ToNormalized()];

        var parsedFiles = QBitContentManager.ParseSeriesFiles(
            request,
            [
                new TorrentFile("Spice And Wolf Vol. 10.cbz", string.Empty, 0),
                new TorrentFile("Spice And Wolf Vol. 11.cbz", string.Empty, 0),
                new TorrentFile("Ookami to Koushinryou Vol. 12.cbz", string.Empty, 0),
                new TorrentFile("A Love Yet to Bloom Vol. 1.cbz", string.Empty, 0),
            ],
            titles,
            new ParserService()
        );

        Assert.Equal(3, parsedFiles.Count);
    }

    [Fact]
    public void ParseSeriesFiles_Grouped_KeepsRequestedFilesWithUnknownTitle()
    {
        var metadata = new MetadataBag();
        metadata.SetKey(RequestConstants.IsGroupedDownload, true);
        var request = CreateDownloadRequestDto(metadata);
        request.SourcePaths = ["pack/Ookami Vol. 12.cbz"];

        var parsedFiles = QBitContentManager.ParseSeriesFiles(
            request,
            [
                new TorrentFile("Ookami Vol. 12.cbz", "pack/Ookami Vol. 12.cbz", 0),
                new TorrentFile("A Love Yet to Bloom Vol. 1.cbz", "pack/A Love Yet to Bloom Vol. 1.cbz", 0),
            ],
            ["Spice and Wolf".ToNormalized()],
            new ParserService()
        );

        Assert.Equal("pack/Ookami Vol. 12.cbz", Assert.Single(parsedFiles).File.FilePath);
    }

    [Fact]
    public async Task FilterFilesToDownload_FiltersNotMonitored()
    {
        var (unitOfWork, _, _) = await CreateDatabase();
        var services = CreateServices(unitOfWork, new ParserService());

        services.ScannerService
            .ScanDirectory(Arg.Any<string>(), Arg.Any<ContentFormat>(), Arg.Any<Format>(), Arg.Any<CancellationToken>())
            .Returns([]);

        var mSeries = new MonitoredSeries
        {
            Title = "Spice and Wolf",
            BaseDir = string.Empty,
            Chapters = [
                new MonitoredChapter
                {
                    Volume = "1",
                    Status = MonitoredChapterStatus.Missing,
                }
            ]
        };

        var file = new TorrentFile("Spice And Wolf Vol. 1.cbz", string.Empty, 0);
        List<QBitContentManager.ParsedTorrentFile> seriesFiles = [
            new(file, services.ParserService.FullParse(file.FileName, ContentFormat.Manga))
        ];

        var filteredFiles = services.QBitContentManager.FilterFilesToDownload(CreateDownloadRequestDto(), string.Empty,
            seriesFiles, mSeries, services.ToResolvedSeries(), CancellationToken.None).ToDownload;

        Assert.Single(filteredFiles);

        mSeries.Chapters[0].Status = MonitoredChapterStatus.NotMonitored;

        filteredFiles = services.QBitContentManager.FilterFilesToDownload(CreateDownloadRequestDto(), string.Empty,
            seriesFiles, mSeries, services.ToResolvedSeries(), CancellationToken.None).ToDownload;

        Assert.Empty(filteredFiles);
    }

    [Fact]
    public async Task FilterFilesToDownload_ManualBatch_OnlyDownloadsMissing()
    {
        var (unitOfWork, _, _) = await CreateDatabase();
        var services = CreateServices(unitOfWork, new ParserService());

        services.ScannerService
            .ScanDirectory(Arg.Any<string>(), Arg.Any<ContentFormat>(), Arg.Any<Format>(), Arg.Any<CancellationToken>())
            .Returns([new OnDiskContent { FileName = "Spice and Wolf Vol. 1.cbz", Volume = "1" }]);

        var mSeries = new MonitoredSeries
        {
            Title = "Spice and Wolf",
            BaseDir = string.Empty,
            Chapters = [
                new MonitoredChapter
                {
                    Volume = "1",
                    Status = MonitoredChapterStatus.Available,
                    FilePath = "Spice and Wolf/Spice and Wolf Vol. 1.cbz",
                },
                new MonitoredChapter
                {
                    Volume = "2",
                    Status = MonitoredChapterStatus.Missing,
                }
            ]
        };

        var seriesFiles = new[] { "Spice And Wolf Vol. 1.cbz", "Spice And Wolf Vol. 2.cbz" }
            .Select(name => new QBitContentManager.ParsedTorrentFile(
                new TorrentFile(name, name, 0), services.ParserService.FullParse(name, ContentFormat.Manga)))
            .ToList();

        var toDownload = services.QBitContentManager.FilterFilesToDownload(CreateDownloadRequestDto(), string.Empty,
            seriesFiles, mSeries, services.ToResolvedSeries(), CancellationToken.None).ToDownload;

        var file = Assert.Single(toDownload);
        Assert.Equal("Spice And Wolf Vol. 2.cbz", file.File.FileName);
        Assert.Null(file.ReplacesPath);
    }

    [Fact]
    public async Task EnsureTorrentAddedAsync_NotAddedAgain()
    {
        var (unitOfWork, _, _) = await CreateDatabase();
        var services = CreateServices(unitOfWork, new ParserService());

        services.QBitClient.GetTorrentsAsync(Arg.Any<TorrentListQuery?>(), Arg.Any<CancellationToken>())
            .Returns([new TorrentInfo {Hash = SpiceAndWolfHash}]);

        await services.QBitContentManager.EnsureTorrentAddedAsync(CreateDownloadRequestDto(), paused: false,
            CancellationToken.None);

        await services.QBitClient.DidNotReceiveWithAnyArgs().AddTorrentsAsync(null!, CancellationToken.None);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task EnsureTorrentAddedAsync_AddsWithPauseState(bool paused)
    {
        var (unitOfWork, _, _) = await CreateDatabase();
        var services = CreateServices(unitOfWork, new ParserService());

        services.QBitClient.GetTorrentsAsync(Arg.Any<TorrentListQuery?>(), Arg.Any<CancellationToken>())
            .Returns([]);

        await services.QBitContentManager.EnsureTorrentAddedAsync(CreateDownloadRequestDto(), paused, CancellationToken.None);

        await services.QBitClient.Received()
            .AddTorrentsAsync(Arg.Is<AddTorrentUrlsRequest>(r => r.Paused == paused), CancellationToken.None);
    }

    [Fact]
    public async Task EnsureTorrentAddedAsync_RelativeDownloadDir_SendsFullPath()
    {
        var (unitOfWork, _, _) = await CreateDatabase();
        var services = CreateServices(unitOfWork, new ParserService());

        await new SettingsService(unitOfWork, Substitute.For<INamingService>())
            .SetSettingAsync(ServerSettingKeys.DownloadDir, "config/downloads");
        services.QBitClient.GetTorrentsAsync(Arg.Any<TorrentListQuery?>(), Arg.Any<CancellationToken>())
            .Returns([]);

        await services.QBitContentManager.EnsureTorrentAddedAsync(CreateDownloadRequestDto(), paused: false, CancellationToken.None);

        var expected = Path.Join(Directory.GetCurrentDirectory(), "config", "downloads", BuildInfo.AppName);
        await services.QBitClient.Received()
            .AddTorrentsAsync(Arg.Is<AddTorrentUrlsRequest>(r => r.DownloadFolder == expected), CancellationToken.None);
    }

    [Fact]
    public async Task SaveExternalDownloadRecord_MetadataIncludesOwnId()
    {
        var (unitOfWork, ctx, _) = await CreateDatabase();

        await QBitContentManager.SaveExternalDownloadRecord(unitOfWork, CreateDownloadRequestDto(), string.Empty, [], [], CancellationToken.None);

        var ed = await ctx.ExternalDownloads.SingleAsync();

        Assert.Equal(ed.Metadata.GetKey(RequestConstants.ExternalDownloadId), ed.Id);
    }

    #endregion

    #region ApplyTorrentFileFiltersAsync

    [Fact]
    public async Task ApplyTorrentFileFiltersAsync_NewDownload_OnlyRequestedFilesEnabled()
    {
        var (unitOfWork, _, _) = await CreateDatabase();
        var services = CreateServices(unitOfWork, new ParserService());

        services.QBitClient
            .GetTorrentContentsAsync(SpiceAndWolfHash, Arg.Any<CancellationToken>())
            .Returns([
                new TorrentContent
                {
                    Index = 0,
                    Name = "Vol1.cbz",
                    Priority = TorrentContentPriority.Minimal
                },
                new TorrentContent
                {
                    Index = 1,
                    Name = "Vol2.cbz",
                    Priority = TorrentContentPriority.Minimal
                },
                new TorrentContent
                {
                    Index = 2,
                    Name = "Vol3.cbz",
                    Priority = TorrentContentPriority.Minimal
                }
            ]);

        var allFiles = new List<QBitContentManager.ParsedTorrentFile>
        {
            new(new TorrentFile("Vol1.cbz", "Vol1.cbz", 0), null!),
            new(new TorrentFile("Vol2.cbz", "Vol2.cbz", 0), null!),
            new(new TorrentFile("Vol3.cbz", "Vol3.cbz", 0), null!)
        };

        var toDownload = new List<QBitContentManager.ParsedTorrentFile>
        {
            allFiles[0],
            allFiles[2]
        };

        await services.QBitContentManager.ApplyTorrentFileFiltersAsync(
            SpiceAndWolfHash,
            allFiles,
            toDownload,
            newDownload: true,
            CancellationToken.None);

        await services.QBitClient.Received()
            .SetFilePriorityAsync(
                SpiceAndWolfHash,
                Arg.Is<IEnumerable<int>>(x => x.SequenceEqual(new[] { 1})),
                TorrentContentPriority.Skip,
                CancellationToken.None);

        await services.QBitClient.DidNotReceive()
            .SetFilePriorityAsync(
                SpiceAndWolfHash,
                Arg.Any<IEnumerable<int>>(),
                TorrentContentPriority.Minimal,
                CancellationToken.None);
    }

    [Fact]
    public async Task ApplyTorrentFileFiltersAsync_ExistingDownload_PreservesNonSeriesSelections()
    {
        var (unitOfWork, _, _) = await CreateDatabase();
        var services = CreateServices(unitOfWork, new ParserService());

        services.QBitClient
            .GetTorrentContentsAsync(SpiceAndWolfHash, Arg.Any<CancellationToken>())
            .Returns([
                new TorrentContent
                {
                    Index = 0,
                    Name = "Vol1.cbz",
                    Priority = TorrentContentPriority.Minimal
                },
                new TorrentContent
                {
                    Index = 1,
                    Name = "Vol2.cbz",
                    Priority = TorrentContentPriority.Minimal
                },
                new TorrentContent
                {
                    Index = 2,
                    Name = "Vol3.cbz",
                    Priority = TorrentContentPriority.Skip
                },
                new TorrentContent
                {
                    Index = 3,
                    Name = "Readme.txt",
                    Priority = TorrentContentPriority.Minimal
                }
            ]);

        var seriesFiles = new List<QBitContentManager.ParsedTorrentFile>
        {
            new(new TorrentFile("Vol1.cbz", "Vol1.cbz", 0), null!),
            new(new TorrentFile("Vol2.cbz", "Vol2.cbz", 0), null!),
            new(new TorrentFile("Vol3.cbz", "Vol3.cbz", 0), null!)
        };

        var wanted = new List<QBitContentManager.ParsedTorrentFile>
        {
            seriesFiles[2]
        };

        await services.QBitContentManager.ApplyTorrentFileFiltersAsync(
            SpiceAndWolfHash,
            seriesFiles,
            wanted,
            newDownload: false,
            CancellationToken.None);

        await services.QBitClient.Received()
            .SetFilePriorityAsync(
                SpiceAndWolfHash,
                Arg.Is<IEnumerable<int>>(x => x.SequenceEqual(new[] { 2 })),
                TorrentContentPriority.Minimal,
                CancellationToken.None);

        await services.QBitClient.Received()
            .SetFilePriorityAsync(
                SpiceAndWolfHash,
                Arg.Is<IEnumerable<int>>(x => x.SequenceEqual(new []{0, 1})),
                TorrentContentPriority.Skip,
                CancellationToken.None);
    }

    [Fact]
    public async Task ApplyTorrentFileFiltersAsync_DoesNothing_WhenAlreadyCorrect()
    {
        var (unitOfWork, _, _) = await CreateDatabase();
        var services = CreateServices(unitOfWork);

        services.QBitClient
            .GetTorrentContentsAsync(SpiceAndWolfHash, Arg.Any<CancellationToken>())
            .Returns([
                new TorrentContent
                {
                    Index = 0,
                    Name = "Vol1.cbz",
                    Priority = TorrentContentPriority.Minimal
                },
                new TorrentContent
                {
                    Index = 1,
                    Name = "Vol2.cbz",
                    Priority = TorrentContentPriority.Skip
                }
            ]);

        var seriesFiles = new List<QBitContentManager.ParsedTorrentFile>
        {
            new(new TorrentFile("Vol1.cbz", "Vol1.cbz", 0), null!),
            new(new TorrentFile("Vol2.cbz", "Vol2.cbz", 0), null!)
        };

        await services.QBitContentManager.ApplyTorrentFileFiltersAsync(
            SpiceAndWolfHash,
            seriesFiles,
            [seriesFiles[0]],
            true,
            CancellationToken.None);

        await services.QBitClient.DidNotReceiveWithAnyArgs()
            .SetFilePriorityAsync(default!, default!, default, default);
    }

    [Fact]
    public async Task ApplyTorrentFileFiltersAsync_RetriesWhenFileListIsEmpty()
    {
        var (unitOfWork, _, _) = await CreateDatabase();
        var services = CreateServices(unitOfWork);

        var calls = 0;
        services.QBitClient
            .GetTorrentContentsAsync(SpiceAndWolfHash, Arg.Any<CancellationToken>())
            .Returns(_ => Interlocked.Increment(ref calls) == 1
                ? Task.FromResult<IReadOnlyList<TorrentContent>>([])
                : Task.FromResult<IReadOnlyList<TorrentContent>>([
                    new TorrentContent { Index = 0, Name = "Vol1.cbz", Priority = TorrentContentPriority.Minimal },
                    new TorrentContent { Index = 1, Name = "Vol2.cbz", Priority = TorrentContentPriority.Minimal }
                ]));

        var allFiles = new List<QBitContentManager.ParsedTorrentFile>
        {
            new(new TorrentFile("Vol1.cbz", "Vol1.cbz", 0), null!),
            new(new TorrentFile("Vol2.cbz", "Vol2.cbz", 0), null!)
        };

        await services.QBitContentManager.ApplyTorrentFileFiltersAsync(
            SpiceAndWolfHash,
            allFiles,
            [allFiles[0]],
            newDownload: true,
            CancellationToken.None);

        await services.QBitClient.Received()
            .SetFilePriorityAsync(
                SpiceAndWolfHash,
                Arg.Is<IEnumerable<int>>(x => x.SequenceEqual(new[] { 1 })),
                TorrentContentPriority.Skip,
                CancellationToken.None);
    }

    [Fact]
    public async Task ApplyTorrentFileFiltersAsync_ThrowsWhenFileListStaysEmpty()
    {
        var (unitOfWork, _, _) = await CreateDatabase();
        var services = CreateServices(unitOfWork);

        services.QBitClient
            .GetTorrentContentsAsync(SpiceAndWolfHash, Arg.Any<CancellationToken>())
            .Returns([]);

        var allFiles = new List<QBitContentManager.ParsedTorrentFile>
        {
            new(new TorrentFile("Vol1.cbz", "Vol1.cbz", 0), null!)
        };

        await Assert.ThrowsAsync<MnemaException>(() => services.QBitContentManager.ApplyTorrentFileFiltersAsync(
            SpiceAndWolfHash,
            allFiles,
            [allFiles[0]],
            newDownload: true,
            CancellationToken.None));
    }

    #endregion

    #region DownloadTorrent start

    [Fact]
    public async Task DownloadTorrent_StartImmediately_AllFiles_AddsUnpausedAndDoesNotResume()
    {
        var (unitOfWork, ctx, _) = await CreateDatabase();
        var services = CreateServices(unitOfWork, new ParserService());

        services.ScannerService.ParseTorrentFile(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new ParsedTorrentInfo("2 GB", [
                new TorrentFile("Spice And Wolf Vol. 1.cbz", "Spice And Wolf Vol. 1.cbz", 1024),
                new TorrentFile("Spice And Wolf Vol. 2.cbz", "Spice And Wolf Vol. 2.cbz", 1024),
            ]));
        services.ScannerService
            .ScanDirectory(Arg.Any<string>(), Arg.Any<ContentFormat>(), Arg.Any<Format>(), Arg.Any<CancellationToken>())
            .Returns([]);
        services.QBitClient.GetTorrentsAsync(Arg.Any<TorrentListQuery?>(), Arg.Any<CancellationToken>())
            .Returns([]);

        await services.QBitContentManager.DownloadTorrent(CreateStartImmediatelyRequest(), CancellationToken.None);

        await services.QBitClient.Received()
            .AddTorrentsAsync(Arg.Is<AddTorrentUrlsRequest>(r => !r.Paused), Arg.Any<CancellationToken>());
        await services.QBitClient.DidNotReceiveWithAnyArgs().ResumeTorrentsAsync(null!, default);
        await services.QBitClient.DidNotReceiveWithAnyArgs().GetTorrentContentsAsync(null!, default);

        var externalDownload = await ctx.ExternalDownloads.SingleAsync();
        Assert.Equal(ContentState.Downloading, externalDownload.State);
    }

    [Fact]
    public async Task DownloadTorrent_StartImmediately_Subset_AddsPausedAndResumes()
    {
        var (unitOfWork, _, _) = await CreateDatabase();
        var services = CreateServices(unitOfWork, new ParserService());

        services.ScannerService.ParseTorrentFile(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new ParsedTorrentInfo("2 GB", [
                new TorrentFile("Spice And Wolf Vol. 1.cbz", "Spice And Wolf Vol. 1.cbz", 1024),
                new TorrentFile("Spice And Wolf Vol. 2.cbz", "Spice And Wolf Vol. 2.cbz", 1024),
            ]));
        services.ScannerService
            .ScanDirectory(Arg.Any<string>(), Arg.Any<ContentFormat>(), Arg.Any<Format>(), Arg.Any<CancellationToken>())
            .Returns([new OnDiskContent { Volume = "1", Chapter = string.Empty }]);
        services.QBitClient.GetTorrentsAsync(Arg.Any<TorrentListQuery?>(), Arg.Any<CancellationToken>())
            .Returns([]);
        services.QBitClient.GetTorrentContentsAsync(SpiceAndWolfHash, Arg.Any<CancellationToken>())
            .Returns([
                new TorrentContent
                {
                    Index = 0,
                    Name = "Spice And Wolf Vol. 1.cbz",
                    Priority = TorrentContentPriority.Minimal
                },
                new TorrentContent
                {
                    Index = 1,
                    Name = "Spice And Wolf Vol. 2.cbz",
                    Priority = TorrentContentPriority.Minimal
                }
            ]);

        await services.QBitContentManager.DownloadTorrent(CreateStartImmediatelyRequest(), CancellationToken.None);

        await services.QBitClient.Received()
            .AddTorrentsAsync(Arg.Is<AddTorrentUrlsRequest>(r => r.Paused), Arg.Any<CancellationToken>());
        await services.QBitClient.Received()
            .SetFilePriorityAsync(
                SpiceAndWolfHash,
                Arg.Is<IEnumerable<int>>(x => x.SequenceEqual(new[] { 0 })),
                TorrentContentPriority.Skip,
                Arg.Any<CancellationToken>());
        await services.QBitClient.Received()
            .ResumeTorrentsAsync(
                Arg.Is<IEnumerable<string>>(x => x.Contains(SpiceAndWolfHash)),
                Arg.Any<CancellationToken>());
    }

    private static void SetupSubsetDownload(Services services, params TorrentInfo[] existing)
    {
        services.ScannerService.ParseTorrentFile(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new ParsedTorrentInfo("2 GB", [
                new TorrentFile("Spice And Wolf Vol. 1.cbz", "Spice And Wolf Vol. 1.cbz", 1024),
                new TorrentFile("Spice And Wolf Vol. 2.cbz", "Spice And Wolf Vol. 2.cbz", 1024),
            ]));
        services.ScannerService
            .ScanDirectory(Arg.Any<string>(), Arg.Any<ContentFormat>(), Arg.Any<Format>(), Arg.Any<CancellationToken>())
            .Returns([new OnDiskContent { Volume = "1", Chapter = string.Empty }]);
        services.QBitClient.GetTorrentsAsync(Arg.Any<TorrentListQuery?>(), Arg.Any<CancellationToken>())
            .Returns(existing);
    }

    [Fact]
    public async Task DownloadTorrent_TorrentAppearsLater_WaitsAndStarts()
    {
        var (unitOfWork, ctx, _) = await CreateDatabase();
        var services = CreateServices(unitOfWork, new ParserService());
        SetupSubsetDownload(services);

        IReadOnlyList<TorrentContent> unknown = [];
        IReadOnlyList<TorrentContent> files =
        [
            new TorrentContent { Index = 0, Name = "Spice And Wolf Vol. 1.cbz", Priority = TorrentContentPriority.Minimal },
            new TorrentContent { Index = 1, Name = "Spice And Wolf Vol. 2.cbz", Priority = TorrentContentPriority.Minimal },
        ];
        services.QBitClient.GetTorrentContentsAsync(SpiceAndWolfHash, Arg.Any<CancellationToken>())
            .Returns(unknown, unknown, unknown, unknown, unknown, files);

        await services.QBitContentManager.DownloadTorrent(CreateStartImmediatelyRequest(), CancellationToken.None);

        await services.QBitClient.Received(1)
            .SetFilePriorityAsync(
                SpiceAndWolfHash,
                Arg.Is<IEnumerable<int>>(x => x.SequenceEqual(new[] { 0 })),
                TorrentContentPriority.Skip,
                Arg.Any<CancellationToken>());
        await services.QBitClient.ReceivedWithAnyArgs(1).ResumeTorrentsAsync(null!, default);
        await services.QBitClient.DidNotReceiveWithAnyArgs().DeleteTorrentsAsync(null!, default, default);
        Assert.Equal(ContentState.Downloading, (await ctx.ExternalDownloads.SingleAsync()).State);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DownloadTorrent_TorrentNeverAppears_OnlyRemovesTorrentsItAdded(bool alreadyAdded)
    {
        var (unitOfWork, ctx, _) = await CreateDatabase();
        var services = CreateServices(unitOfWork, new ParserService());
        SetupSubsetDownload(services, alreadyAdded ? [new TorrentInfo { Hash = SpiceAndWolfHash }] : []);
        services.QBitClient.GetTorrentContentsAsync(SpiceAndWolfHash, Arg.Any<CancellationToken>()).Returns([]);

        await services.QBitContentManager.DownloadTorrent(CreateStartImmediatelyRequest(), CancellationToken.None);

        await services.QBitClient.DidNotReceiveWithAnyArgs().ResumeTorrentsAsync(null!, default);
        await services.QBitClient.Received(alreadyAdded ? 0 : 1)
            .DeleteTorrentsAsync(Arg.Is<IEnumerable<string>>(x => x.SequenceEqual(new[] { SpiceAndWolfHash })), false, Arg.Any<CancellationToken>());
        Assert.Equal(0, await ctx.ExternalDownloads.CountAsync());
    }

    [Fact]
    public async Task DownloadTorrent_CancelledWhileWaitingForFiles_LeavesNothingBehind()
    {
        var (unitOfWork, ctx, _) = await CreateDatabase();
        var services = CreateServices(unitOfWork, new ParserService());
        SetupSubsetDownload(services);

        using var cts = new CancellationTokenSource();
        services.QBitClient.GetTorrentContentsAsync(SpiceAndWolfHash, Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                cts.Cancel();
                return (IReadOnlyList<TorrentContent>)[];
            });

        await services.QBitContentManager.DownloadTorrent(CreateStartImmediatelyRequest(), cts.Token);

        Assert.Equal(0, await ctx.ExternalDownloads.CountAsync());
        await services.QBitClient.ReceivedWithAnyArgs(1).DeleteTorrentsAsync(null!, default, default);
    }

    [Fact]
    public async Task DownloadTorrent_StartImmediately_ExistingTorrent_Resumes()
    {
        var (unitOfWork, ctx, _) = await CreateDatabase();
        var services = CreateServices(unitOfWork, new ParserService());

        services.ScannerService.ParseTorrentFile(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new ParsedTorrentInfo("1 GB", [
                new TorrentFile("Spice And Wolf Vol. 1.cbz", "Spice And Wolf Vol. 1.cbz", 1024),
            ]));
        services.ScannerService
            .ScanDirectory(Arg.Any<string>(), Arg.Any<ContentFormat>(), Arg.Any<Format>(), Arg.Any<CancellationToken>())
            .Returns([]);
        services.QBitClient.GetTorrentsAsync(Arg.Any<TorrentListQuery?>(), Arg.Any<CancellationToken>())
            .Returns([new TorrentInfo { Hash = SpiceAndWolfHash }]);
        // Skipped when the torrent was added
        services.QBitClient.GetTorrentContentsAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns([
                new TorrentContent { Index = 0, Name = "Spice And Wolf Vol. 1.cbz", Priority = TorrentContentPriority.Skip },
            ]);

        await services.QBitContentManager.DownloadTorrent(CreateStartImmediatelyRequest(), CancellationToken.None);

        await services.QBitClient.DidNotReceiveWithAnyArgs().AddTorrentsAsync(null!, default);
        await services.QBitClient.Received()
            .SetFilePriorityAsync(
                SpiceAndWolfHash,
                Arg.Is<IEnumerable<int>>(x => x.SequenceEqual(new[] { 0 })),
                TorrentContentPriority.Minimal,
                Arg.Any<CancellationToken>());
        await services.QBitClient.Received()
            .ResumeTorrentsAsync(
                Arg.Is<IEnumerable<string>>(x => x.Contains(SpiceAndWolfHash)),
                Arg.Any<CancellationToken>());

        var externalDownload = await ctx.ExternalDownloads.SingleAsync();
        Assert.Equal(ContentState.Downloading, externalDownload.State);
    }

    [Fact]
    public async Task DownloadTorrent_Waiting_AllFiles_AddsPaused()
    {
        var (unitOfWork, ctx, _) = await CreateDatabase();
        var services = CreateServices(unitOfWork, new ParserService());

        services.ScannerService.ParseTorrentFile(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new ParsedTorrentInfo("1 GB", [
                new TorrentFile("Spice And Wolf Vol. 1.cbz", "Spice And Wolf Vol. 1.cbz", 1024),
            ]));
        services.ScannerService
            .ScanDirectory(Arg.Any<string>(), Arg.Any<ContentFormat>(), Arg.Any<Format>(), Arg.Any<CancellationToken>())
            .Returns([]);
        services.QBitClient.GetTorrentsAsync(Arg.Any<TorrentListQuery?>(), Arg.Any<CancellationToken>())
            .Returns([]);

        await services.QBitContentManager.DownloadTorrent(CreateDownloadRequestDto(), CancellationToken.None);

        await services.QBitClient.Received()
            .AddTorrentsAsync(Arg.Is<AddTorrentUrlsRequest>(r => r.Paused), Arg.Any<CancellationToken>());
        await services.QBitClient.DidNotReceiveWithAnyArgs().ResumeTorrentsAsync(null!, default);

        var externalDownload = await ctx.ExternalDownloads.SingleAsync();
        Assert.Equal(ContentState.Waiting, externalDownload.State);
    }

    [Fact]
    public async Task DownloadTorrent_StartImmediately_VolumeAlreadyOnDisk_SkipsWithoutMissingMetadataHalt()
    {
        var (unitOfWork, ctx, _) = await CreateDatabase();
        var services = CreateServices(unitOfWork, new ParserService());

        var series = CreateMonitoredSeries();
        series.Chapters = [CreateMonitoredChapter(series, "10", string.Empty, MonitoredChapterStatus.Missing, 10, "Vol 10")];
        unitOfWork.MonitoredSeriesRepository.Add(series);
        await unitOfWork.CommitAsync();

        var metadata = new MetadataBag();
        metadata.SetKey(RequestConstants.MonitoredSeriesId, series.Id);
        var request = CreateDownloadRequestDto(metadata);
        request.StartImmediately = true;

        services.ScannerService.ParseTorrentFile(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new ParsedTorrentInfo("1 GB", [
                new TorrentFile("Spice And Wolf Vol. 10.cbz", "Spice And Wolf Vol. 10.cbz", 1024),
            ]));
        services.ScannerService
            .ScanDirectory(Arg.Any<string>(), Arg.Any<ContentFormat>(), Arg.Any<Format>(), Arg.Any<CancellationToken>())
            .Returns([new OnDiskContent { Volume = "10", Chapter = string.Empty }]);
        services.QBitClient.GetTorrentsAsync(Arg.Any<TorrentListQuery?>(), Arg.Any<CancellationToken>())
            .Returns([]);

        await services.QBitContentManager.DownloadTorrent(request, CancellationToken.None);

        Assert.True(request.StartImmediately);
        await services.QBitClient.DidNotReceiveWithAnyArgs().AddTorrentsAsync(null!, default);
        await services.QBitClient.DidNotReceiveWithAnyArgs().ResumeTorrentsAsync(null!, default);
        Assert.Equal(0, await ctx.ExternalDownloads.CountAsync());
    }

    [Fact]
    public async Task DownloadTorrent_StartImmediately_UnmatchedNewVolume_HaltsAsMissingMetadata()
    {
        var (unitOfWork, ctx, _) = await CreateDatabase();
        var services = CreateServices(unitOfWork, new ParserService());

        var series = CreateMonitoredSeries();
        series.Chapters = [CreateMonitoredChapter(series, "1", string.Empty, MonitoredChapterStatus.Missing, 1, "Vol 1")];
        unitOfWork.MonitoredSeriesRepository.Add(series);
        await unitOfWork.CommitAsync();

        var metadata = new MetadataBag();
        metadata.SetKey(RequestConstants.MonitoredSeriesId, series.Id);
        metadata.SetKey(RequestConstants.IgnoreNonMatchedVolumes, true);
        var request = CreateDownloadRequestDto(metadata);
        request.StartImmediately = true;

        services.ScannerService.ParseTorrentFile(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new ParsedTorrentInfo("1 GB", [
                new TorrentFile("Spice And Wolf Vol. 2.cbz", "Spice And Wolf Vol. 2.cbz", 1024),
            ]));
        services.ScannerService
            .ScanDirectory(Arg.Any<string>(), Arg.Any<ContentFormat>(), Arg.Any<Format>(), Arg.Any<CancellationToken>())
            .Returns([]);
        services.QBitClient.GetTorrentsAsync(Arg.Any<TorrentListQuery?>(), Arg.Any<CancellationToken>())
            .Returns([]);
        services.QBitClient.GetTorrentContentsAsync(SpiceAndWolfHash, Arg.Any<CancellationToken>())
            .Returns([
                new TorrentContent
                {
                    Index = 0,
                    Name = "Spice And Wolf Vol. 2.cbz",
                    Priority = TorrentContentPriority.Minimal
                }
            ]);

        await services.QBitContentManager.DownloadTorrent(request, CancellationToken.None);

        Assert.False(request.StartImmediately);
        await services.QBitClient.Received()
            .AddTorrentsAsync(Arg.Is<AddTorrentUrlsRequest>(r => r.Paused), Arg.Any<CancellationToken>());
        await services.QBitClient.DidNotReceiveWithAnyArgs().ResumeTorrentsAsync(null!, default);

        var externalDownload = await ctx.ExternalDownloads.SingleAsync();
        Assert.Equal(ContentState.Waiting, externalDownload.State);
        Assert.All(externalDownload.Files, f => Assert.False(f.Selected));
    }

    #endregion

    [Fact]
    public async Task DownloadTorrent_ExistingDownload_DoesNotAddSecondRow()
    {
        var (unitOfWork, ctx, _) = await CreateDatabase();
        var services = CreateServices(unitOfWork);

        unitOfWork.ExternalDownloadRepository.Add(new ExternalDownload
        {
            ExternalId = SpiceAndWolfHash,
            Title = "Spice and Wolf",
            BaseDir = "Manga",
            Provider = Provider.Nyaa,
            State = ContentState.Queued,
            Metadata = new MetadataBag(),
            Files = []
        });
        await unitOfWork.CommitAsync();

        await services.QBitContentManager.DownloadTorrent(CreateDownloadRequestDto(), CancellationToken.None);

        Assert.Equal(1, await ctx.ExternalDownloads.CountAsync());
        await services.QBitClient.DidNotReceiveWithAnyArgs().AddTorrentsAsync(null!, default);
    }

    #region CleanupTorrent

    [Fact]
    public async Task CleanupTorrent_GroupedDownload_CleansFinishedRowButKeepsWaitingRow()
    {
        var (unitOfWork, ctx, _) = await CreateDatabase();
        var services = CreateServices(unitOfWork);

        var finished = CreateExternalDownload(ContentState.Downloading);
        var waiting = CreateExternalDownload(ContentState.Waiting);
        unitOfWork.ExternalDownloadRepository.Add(finished);
        unitOfWork.ExternalDownloadRepository.Add(waiting);
        await unitOfWork.CommitAsync();

        services.QBitClient.GetTorrentsAsync(Arg.Any<TorrentListQuery?>(), Arg.Any<CancellationToken>())
            .Returns([new TorrentInfo { Hash = SpiceAndWolfHash, State = TorrentState.Uploading, Progress = 1.0 }]);
        services.QBitClient.GetTorrentContentsAsync(SpiceAndWolfHash, Arg.Any<CancellationToken>())
            .Returns([new TorrentContent { Index = 0, Name = "Spice and Wolf v01.cbz", Priority = TorrentContentPriority.Minimal, Progress = 1 }]);

        await services.QBitContentManager.CleanupTorrent(SpiceAndWolfHash, CancellationToken.None);

        var remaining = await ctx.ExternalDownloads.SingleAsync();
        Assert.Equal(waiting.Id, remaining.Id);
        Assert.Equal(ContentState.Waiting, remaining.State);

        await services.CleanupService.Received(1)
            .CleanupAsync(Arg.Is<ExternalDownloadContent>(c => c.DownloadInfo.Id == finished.Id.ToString()), Arg.Any<CancellationToken>());
        await services.CleanupService.DidNotReceive()
            .CleanupAsync(Arg.Is<ExternalDownloadContent>(c => c.DownloadInfo.Id == waiting.Id.ToString()), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CleanupTorrent_AllRowsWaiting_KeepsEverything()
    {
        var (unitOfWork, ctx, _) = await CreateDatabase();
        var services = CreateServices(unitOfWork);

        var waiting = CreateExternalDownload(ContentState.Waiting);
        unitOfWork.ExternalDownloadRepository.Add(waiting);
        await unitOfWork.CommitAsync();

        services.QBitClient.GetTorrentsAsync(Arg.Any<TorrentListQuery?>(), Arg.Any<CancellationToken>())
            .Returns([new TorrentInfo { Hash = SpiceAndWolfHash, State = TorrentState.Uploading, Progress = 1.0 }]);

        await services.QBitContentManager.CleanupTorrent(SpiceAndWolfHash, CancellationToken.None);

        var remaining = await ctx.ExternalDownloads.SingleAsync();
        Assert.Equal(waiting.Id, remaining.Id);
        Assert.Equal(ContentState.Waiting, remaining.State);

        await services.CleanupService.DidNotReceiveWithAnyArgs().CleanupAsync(null!, default);
    }

    [Fact]
    public async Task CleanupTorrent_GroupedDownload_KeepsRowThatIsStillDownloading()
    {
        var (unitOfWork, ctx, _) = await CreateDatabase();
        var services = CreateServices(unitOfWork);

        var finished = CreateExternalDownload(ContentState.Downloading);
        var downloading = CreateExternalDownload(ContentState.Downloading);
        downloading.Files.ForEach(f => f.Selected = !f.Selected);
        unitOfWork.ExternalDownloadRepository.Add(finished);
        unitOfWork.ExternalDownloadRepository.Add(downloading);
        await unitOfWork.CommitAsync();

        services.QBitClient.GetTorrentsAsync(Arg.Any<TorrentListQuery?>(), Arg.Any<CancellationToken>())
            .Returns([new TorrentInfo { Hash = SpiceAndWolfHash, State = TorrentState.StalledUpload, Progress = 1.0 }]);
        services.QBitClient.GetTorrentContentsAsync(SpiceAndWolfHash, Arg.Any<CancellationToken>())
            .Returns([
                new TorrentContent { Index = 0, Name = "Spice and Wolf v01.cbz", Priority = TorrentContentPriority.Minimal, Progress = 1 },
                new TorrentContent { Index = 1, Name = "Spice and Wolf v02.cbz", Priority = TorrentContentPriority.Minimal, Progress = 0.2 },
            ]);

        await services.QBitContentManager.CleanupTorrent(SpiceAndWolfHash, CancellationToken.None);

        var remaining = await ctx.ExternalDownloads.SingleAsync();
        Assert.Equal(downloading.Id, remaining.Id);
        Assert.Equal(ContentState.Downloading, remaining.State);
        await services.CleanupService.ReceivedWithAnyArgs(1).CleanupAsync(null!, default);
    }

    [Theory]
    [InlineData(0.99, TorrentContentPriority.Minimal, false)]
    [InlineData(1, TorrentContentPriority.Minimal, true)]
    [InlineData(0.2, TorrentContentPriority.Skip, true)]
    public void HasFinishedFiles_ChecksTheSelectedFiles(double progress, TorrentContentPriority priority, bool expected)
    {
        var download = CreateExternalDownload(ContentState.Downloading);

        Assert.Equal(expected, QBitContentManager.HasFinishedFiles(download, [
            new TorrentContent { Index = 0, Name = "Spice and Wolf v01.cbz", Priority = priority, Progress = progress },
            // Not selected for this download
            new TorrentContent { Index = 1, Name = "Spice and Wolf v02.cbz", Priority = TorrentContentPriority.Minimal, Progress = 0 },
        ]));
    }

    [Fact]
    public void HasFinishedFiles_WithoutTorrentFiles_IsNotFinished()
    {
        Assert.False(QBitContentManager.HasFinishedFiles(CreateExternalDownload(ContentState.Downloading), []));
    }

    [Theory]
    [InlineData(0.2, false)]
    [InlineData(1, true)]
    public async Task TorrentWatcher_SeedingTorrent_OnlyQueuesCleanupForFinishedFiles(double progress, bool queued)
    {
        var (unitOfWork, _, _) = await CreateDatabase();
        var services = CreateServices(unitOfWork);

        unitOfWork.ExternalDownloadRepository.Add(CreateExternalDownload(ContentState.Downloading));
        await unitOfWork.CommitAsync();

        services.QBitClient.GetTorrentsAsync(Arg.Any<TorrentListQuery?>(), Arg.Any<CancellationToken>())
            .Returns([new TorrentInfo { Hash = SpiceAndWolfHash, State = TorrentState.StalledUpload, Progress = 0.9 }]);
        services.QBitClient.GetTorrentContentsAsync(SpiceAndWolfHash, Arg.Any<CancellationToken>())
            .Returns([new TorrentContent { Index = 0, Name = "Spice and Wolf v01.cbz", Priority = TorrentContentPriority.Minimal, Progress = progress }]);

        await services.QBitContentManager.TorrentWatcher(CancellationToken.None);

        Assert.Equal(queued, services.QBitContentManager.CleanupTorrents.ContainsKey(SpiceAndWolfHash));
    }

    #endregion

}
