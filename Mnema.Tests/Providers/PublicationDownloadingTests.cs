using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Abstractions;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using JetBrains.Annotations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Mnema.API.Connections;
using Mnema.API.Content.Downloads;
using Mnema.API.Content.Parsing;
using Mnema.API.Content.Providers;
using Mnema.API.Content.Publication;
using Mnema.API.Content.Releases;
using Mnema.API.Content.Scanning;
using Mnema.API.Data;
using Mnema.API.Images;
using Mnema.API.Metadata;
using Mnema.API.Notifications;
using Mnema.API.Settings;
using Mnema.Common;
using Mnema.Models.DTOs;
using Mnema.Models.DTOs.Content;
using Mnema.Models.Entities;
using Mnema.Models.Entities.Content;
using Mnema.Models.Entities.User;
using Mnema.Models.Enums;
using Mnema.Models.Internal;
using Mnema.Models.Publication;
using Mnema.Providers.Cleanup;
using Mnema.Providers.Managers.Publication;
using Mnema.Services;
using Mnema.Tests.Common;
using NSubstitute;

namespace Mnema.Tests.Providers;

[TestSubject(typeof(Publication))]
public sealed class PublicationDownloadingTests : IDisposable
{
    private const string PrimaryUrl = "https://primary.test/1.jpg";
    private const string FallbackUrl = "https://fallback.test/1.jpg";

    private readonly string _root = Directory.CreateTempSubdirectory("mnema-tests-").FullName;
    private readonly IPublicationManager _manager = Substitute.For<IPublicationManager>();
    private readonly IScannerService _scanner = Substitute.For<IScannerService>();
    private readonly IConnectionService _connections = Substitute.For<IConnectionService>();
    private readonly List<string> _requested = [];
    private readonly List<string> _attempted = [];

    private string LibraryDir => Path.Join(_root, "library", "Manga", "Contract Sisters");

    public void Dispose() => Directory.Delete(_root, true);

    [Fact]
    public async Task TimedOutImageIsRetriedWithTheFallback()
    {
        var pub = CreateSut(url => url == PrimaryUrl);

        await pub.DownloadContentAsync(new CancellationTokenSource());

        Assert.Equal([PrimaryUrl, FallbackUrl], _requested);
        Assert.Null(pub.FailureReason);
        await _manager.Received(1).StopDownload(Arg.Is<StopRequestDto>(r => !r.DeleteFiles));
    }

    [Fact]
    public async Task TimeoutOnEveryAttemptFailsTheDownload()
    {
        var pub = CreateSut(_ => true);

        await pub.DownloadContentAsync(new CancellationTokenSource());

        Assert.NotNull(pub.FailureReason);
        await _manager.Received(1).StopDownload(Arg.Is<StopRequestDto>(r => r.DeleteFiles));
    }

    [Fact]
    public async Task BrokenChapterDoesNotAffectTheOthers()
    {
        var pub = CreateSut(_ => false, 3, id => id == "chapter1");

        await pub.DownloadContentAsync(new CancellationTokenSource());
        await pub.Cleanup();

        Assert.Equal(["chapter", "chapter1", "chapter2", "chapter1"], _attempted);
        await _manager.Received(1).StopDownload(Arg.Is<StopRequestDto>(r => !r.DeleteFiles));
        Assert.Equal(2, Directory.GetFiles(LibraryDir).Length);
        Assert.Equal("chapter1", Assert.Single(pub.TrackedFiles, f => f.State == AcquiredFileState.Failed).ReleaseId);

        _connections.Received(1).CommunicateDownloadFinished(Arg.Is<DownloadInfo>(i =>
            i.Problems!.Downloaded == 2 && i.Problems.Total == 3
            && i.Problems.Chapters.Single().ChapterId == "chapter1" && i.Problems.Chapters.Single().Error == "404 (Not Found)"));
        _connections.DidNotReceiveWithAnyArgs().CommunicateDownloadFailure(default!, default!);
    }

    [Fact]
    public async Task ChapterWithBrokenImageLeavesNothingBehind()
    {
        // Both attempts at the only image of the first chapter, twice
        var requests = 0;
        var pub = CreateSut(_ => ++requests is 1 or 2 or 4 or 5, 2);

        await pub.DownloadContentAsync(new CancellationTokenSource());

        Assert.Single(Directory.GetDirectories(pub.StagingRoot));
        await _manager.Received(1).StopDownload(Arg.Is<StopRequestDto>(r => !r.DeleteFiles));
    }

    [Fact]
    public async Task ChapterThatWorksOnTheRetryIsNotAProblem()
    {
        var pub = CreateSut(_ => false, 2, id => id == "chapter" && _attempted.Count == 1);

        await pub.DownloadContentAsync(new CancellationTokenSource());
        await pub.Cleanup();

        Assert.Equal(2, Directory.GetFiles(LibraryDir).Length);
        _connections.Received(1).CommunicateDownloadFinished(Arg.Is<DownloadInfo>(i => i.Problems == null));
    }

    [Fact]
    public async Task StopsAfterTooManyFailuresInARow()
    {
        var pub = CreateSut(_ => false, 8, _ => true);

        await pub.DownloadContentAsync(new CancellationTokenSource());

        // The retry starts with the ones that were skipped
        Assert.Equal(["chapter", "chapter1", "chapter2", "chapter3", "chapter4",
            "chapter5", "chapter6", "chapter7", "chapter", "chapter1"], _attempted);
        Assert.Equal("404 (Not Found)", pub.FailureReason);
        await _manager.Received(1).StopDownload(Arg.Is<StopRequestDto>(r => r.DeleteFiles));
    }

    [Fact]
    public async Task DirectDownloadsAreImported()
    {
        using var archive = new MemoryStream();
        await using (var zip = new ZipArchive(archive, ZipArchiveMode.Create, leaveOpen: true))
        {
            await using var page = await zip.CreateEntry("page.jpg").OpenAsync();
            page.WriteByte(1);
        }

        var pub = CreateSut(_ => false, 2, id => id == "chapter1", Provider.MadoKami,
            new FileIoWorker(Substitute.For<ILogger<FileIoWorker>>(), new FileSystem()), "https://primary.test/1.cbz", archive.ToArray());

        await pub.DownloadContentAsync(new CancellationTokenSource());
        await new PublicationCleanupService(CreateRawFileCleanupService()).CleanupAsync(pub);

        Assert.Single(Directory.GetFiles(LibraryDir, "*.cbz"));
        Assert.Single(pub.TrackedFiles, f => f.State == AcquiredFileState.Imported);
        _connections.Received(1).CommunicateDownloadFinished(Arg.Is<DownloadInfo>(i =>
            i.Problems!.Downloaded == 1 && i.Problems.Chapters.Single().ChapterId == "chapter1"));
    }

    private RawFileCleanupService CreateRawFileCleanupService()
    {
        var fileSystem = new FileSystem();
        var parser = new ParserService();

        var settings = Substitute.For<ISettingsService>();
        settings.GetSettingAsync(ServerSettingKeys.DownloadDir, Arg.Any<CancellationToken>()).Returns(Path.Join(_root, "downloads"));
        var unitOfWork = Substitute.For<IUnitOfWork>();
        unitOfWork.SettingsRepository.GetPreferencesAsync().Returns(CreatePreferences());

        return new RawFileCleanupService(Substitute.For<ILogger<RawFileCleanupService>>(),
            new NamingService(Substitute.For<ILogger<NamingService>>(), parser), parser, fileSystem,
            Substitute.For<IMetadataService>(), new ApplicationConfiguration { BaseDir = Path.Join(_root, "library") }, settings, unitOfWork,
            [new ArchiveFormatHandler(Substitute.For<ILogger<ArchiveFormatHandler>>(), fileSystem, Substitute.For<IImageService>(), parser, new HttpClient())],
            Substitute.For<IMetadataResolver>(), Substitute.For<IMessageService>(), Substitute.For<IUpgradeService>());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task OldFileIsOnlyRemovedOnceReplaced(bool replacementSucceeds)
    {
        Directory.CreateDirectory(LibraryDir);
        var oldFile = Path.Join(LibraryDir, "old.cbz");
        await File.WriteAllTextAsync(oldFile, "old");

        var pub = CreateSut(_ => false);
        ExistingFile(oldFile);
        pub.FilterAlreadyDownloadedContent(CancellationToken.None);
        Assert.Single(pub.ToRemovePaths);

        await pub.DownloadContentAsync(new CancellationTokenSource());
        if (!replacementSucceeds) Directory.Delete(pub.StagingRoot, true);
        await pub.Cleanup();

        Assert.Equal(!replacementSucceeds, File.Exists(oldFile));
        Assert.Equal(replacementSucceeds ? [oldFile] : [], pub.RemovedPaths);
        // No leftovers from zipping
        Assert.Single(Directory.GetFiles(LibraryDir));
    }

    [Fact]
    public async Task ReplacementWithTheSameNameIsKept()
    {
        Directory.CreateDirectory(LibraryDir);

        var first = CreateSut(_ => false);
        await first.DownloadContentAsync(new CancellationTokenSource());
        await first.Cleanup();

        var file = Assert.Single(Directory.GetFiles(LibraryDir));
        await File.WriteAllTextAsync(file, "old");

        var second = CreateSut(_ => false);
        ExistingFile(file);
        second.FilterAlreadyDownloadedContent(CancellationToken.None);
        await second.DownloadContentAsync(new CancellationTokenSource());
        await second.Cleanup();

        Assert.NotEqual("old", await File.ReadAllTextAsync(file));
    }

    [Fact]
    public async Task CanBeDisposedBeforeTheDownloadStarted()
    {
        await CreateSut(_ => false).DisposeAsync();
    }

    [Theory]
    [InlineData(ImageFormat.Upstream)]
    [InlineData(ImageFormat.Webp)]
    public async Task StalledImageTimesOut(ImageFormat format)
    {
        using var noise = NetVips.Image.Gaussnoise(1000, 1000);
        var jpeg = noise.Cast(NetVips.Enums.BandFormat.Uchar).JpegsaveBuffer();

        // Sends half of the image, and then nothing
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        using var client = new HttpClient();
        var response = client.GetStreamAsync($"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/1.jpg");
        using var connection = await listener.AcceptTcpClientAsync();
        await connection.GetStream().WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Length: {jpeg.Length}\r\n\r\n"));
        await connection.GetStream().WriteAsync(jpeg.AsMemory(0, jpeg.Length / 2));

        var imageService = new ImageService(Substitute.For<ILogger<ImageService>>(), Substitute.For<ISettingsService>(), TestMetrics.Download());
        var worker = new ImageIoWorker(Substitute.For<ILogger<ImageIoWorker>>(), imageService)
        {
            ReadTimeout = TimeSpan.FromMilliseconds(500),
        };
        var preferences = CreatePreferences();
        preferences.ImageFormat = format;

        var work = Task.Run(async () => await worker.HandleIoWork("", "",
            new IoWork(preferences, await response, _root, PrimaryUrl, 1, ""), new CancellationTokenSource()));

        var ex = await Record.ExceptionAsync(() => work.WaitAsync(TimeSpan.FromSeconds(20)));
        Assert.NotNull(ex);
        Assert.True(work.IsFaulted || work.IsCanceled, "The worker is still waiting for the image");
    }

    [Fact]
    public async Task FileCanBeRetriedAfterAnInterruptedDownload()
    {
        var chapterDir = Directory.CreateDirectory(Path.Join(_root, "chapter")).FullName;
        var worker = new FileIoWorker(Substitute.For<ILogger<FileIoWorker>>(), new FileSystem());

        await Assert.ThrowsAsync<IOException>(() =>
            worker.HandleIoWork("", "", Work(new BrokenStream(), chapterDir), new CancellationTokenSource()));
        await worker.HandleIoWork("", "", Work(new MemoryStream([1, 2, 3]), chapterDir), new CancellationTokenSource());

        Assert.Equal([1, 2, 3], await File.ReadAllBytesAsync(chapterDir + ".jpg"));
        Assert.False(Directory.Exists(chapterDir));
    }

    private static IoWork Work(Stream stream, string path) => new(CreatePreferences(), stream, path, PrimaryUrl, 1, "");

    private void ExistingFile(string path)
    {
        _scanner.ScanDirectory(default!, default, default, default).ReturnsForAnyArgs([
            new OnDiskContent { Path = path, FileName = "old", SeriesName = "old", Volume = "", Chapter = "5" },
        ]);
    }

    private static Preferences CreatePreferences() => new()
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
    };

    private Publication CreateSut(Func<string, bool> timesOut, int chapters = 1, Func<string, bool>? isBroken = null,
        Provider provider = Provider.Mangadex, IIoHandler? ioHandler = null, string url = PrimaryUrl, byte[]? body = null)
    {

        var settings = Substitute.For<ISettingsService>();
        settings.GetSettingsAsync(Arg.Any<CancellationToken>()).ReturnsForAnyArgs(new ServerSettingsDto { MaxConcurrentImages = 1 });

        var repository = Substitute.For<IRepository>();
        repository.ChapterUrls(default!, default!, default)
            .ReturnsForAnyArgs(call =>
            {
                var id = call.Arg<Chapter>().Id;
                _attempted.Add(id);
                if (isBroken?.Invoke(id) == true) throw new HttpRequestException("404 (Not Found)");
                return new List<DownloadUrl> { new(url, FallbackUrl) };
            });

        var httpClientFactory = Substitute.For<IHttpClientFactory>();
        httpClientFactory.CreateClient(Arg.Any<string>()).Returns(_ => new HttpClient(new StubHandler(requested =>
        {
            _requested.Add(requested);
            return timesOut(requested);
        }, body ?? [1, 2, 3])) { Timeout = TimeSpan.FromMilliseconds(200) });

        var col = new ServiceCollection();
        col.AddSingleton(new ApplicationConfiguration { BaseDir = Path.Join(_root, "library") });
        col.AddSingleton(TestMetrics.Download());
        col.AddSingleton(Substitute.For<ILogger<Publication>>());
        col.AddSingleton(_connections);
        col.AddSingleton<IFileSystem>(new FileSystem());
        col.AddSingleton(Substitute.For<IMessageService>());
        col.AddKeyedSingleton<IContentManager>(provider, _manager);
        col.AddKeyedSingleton(provider, repository);
        col.AddSingleton(httpClientFactory);
        col.AddSingleton(settings);
        col.AddSingleton(Substitute.For<IUnitOfWork>());
        col.AddSingleton(_scanner);
        col.AddSingleton(Substitute.For<IMetadataService>());
        col.AddSingleton<INamingService>(new NamingService(Substitute.For<ILogger<NamingService>>(), new ParserService()));
        col.AddKeyedSingleton(provider, ioHandler ?? Substitute.For<IIoHandler>());
        col.AddSingleton(Substitute.For<IMetadataResolver>());
        col.AddSingleton<IParserService>(new ParserService());

        var request = new DownloadRequestDto
        {
            Provider = provider,
            Id = "series",
            BaseDir = "Manga",
            TempTitle = "Contract Sisters",
            Metadata = new MetadataBag(),
        };

        var pub = new Publication(col.BuildServiceProvider().CreateScope(), provider, request, Path.Join(_root, "downloads"))
        {
            Series = new Series
            {
                Id = "series",
                Title = "Contract Sisters",
                Summary = "",
                Status = PublicationStatus.Ongoing,
                Tags = [],
                People = [],
                Links = [],
                Chapters = Enumerable.Range(0, chapters).Select(i => new Chapter
                {
                    Id = i == 0 ? "chapter" : $"chapter{i}", Title = "", VolumeMarker = "1", ChapterMarker = $"{5 + i}",
                }).ToList(),
            },
            Preferences = CreatePreferences(),
            ChapterRetryDelay = TimeSpan.Zero,
        };
        _manager.GetPublicationById("series").Returns(pub);
        MakeReady(pub);

        return pub;
    }

    // Loading is not under test here
    private static void MakeReady(Publication pub)
    {
        typeof(Publication).GetProperty(nameof(Publication.State))!.SetValue(pub, ContentState.Ready);
        foreach (var chapter in pub.Series!.Chapters) pub.QueuedChapters.Add(chapter.Id);
    }

    private sealed class StubHandler(Func<string, bool> timesOut, byte[] body) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (timesOut(request.RequestUri!.ToString())) await Task.Delay(Timeout.Infinite, cancellationToken);

            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(body) };
        }
    }

    private sealed class BrokenStream() : MemoryStream([1])
    {
        public override Task CopyToAsync(Stream destination, int bufferSize, CancellationToken cancellationToken)
        {
            destination.WriteByte(1);
            throw new IOException("Connection lost");
        }
    }
}
