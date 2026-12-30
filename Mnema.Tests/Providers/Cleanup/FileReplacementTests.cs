using System;
using System.IO;
using System.IO.Abstractions;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Mnema.API.Content.Downloads;
using Mnema.API.Content.Parsing;
using Mnema.API.Content.Releases;
using Mnema.API.Data;
using Mnema.API.Images;
using Mnema.API.Metadata;
using Mnema.API.Notifications;
using Mnema.API.Settings;
using Mnema.Common;
using Mnema.Integrations.QBittorrent;
using Mnema.Models.DTOs.Content;
using Mnema.Models.Entities;
using Mnema.Models.Entities.Content;
using Mnema.Models.Entities.User;
using Mnema.Models.Enums;
using Mnema.Models.Internal;
using Mnema.Models.Publication;
using Mnema.Providers.Cleanup;
using Mnema.Providers.Managers.QBit;
using Mnema.Services;
using NSubstitute;

namespace Mnema.Tests.Providers.Cleanup;

public sealed class FileReplacementTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("mnema-replace").FullName;
    private readonly IUpgradeService _upgradeService = Substitute.For<IUpgradeService>();
    private readonly INamingService _namingService = Substitute.For<INamingService>();

    private string Library => Path.Join(_root, "library", "Manga", "Demo");

    public FileReplacementTests()
    {
        Directory.CreateDirectory(Library);
        Directory.CreateDirectory(Path.Join(_root, "downloads"));
        _namingService.GetChapterFileName(default!, default!, default!, default).ReturnsForAnyArgs(c => $"Demo Vol. {c.ArgAt<Chapter>(2).VolumeMarker}");
        _upgradeService.MayReplace(default, default!, default!, default).ReturnsForAnyArgs(true);
    }

    public void Dispose() => Directory.Delete(_root, true);

    [Fact]
    public async Task MissingFile_FailsTheImport_AndImportsTheOthers()
    {
        var missing = Download("missing.cbz", "1", "new.jpg");
        File.Delete(Path.Join(_root, "downloads", "missing.cbz"));
        var good = Download("good.cbz", "2", "new.jpg");

        await Assert.ThrowsAsync<FileNotFoundException>(() => Import(missing, good));

        Assert.Equal(["Demo Vol. 2.cbz"], LibraryFiles());
        Assert.False(missing.Processed);
        Assert.NotNull(good.ImportedPath);
    }

    [Fact]
    public async Task CoverThatCannotBeLoaded_DoesNotFailTheImport()
    {
        var file = Download("new.cbz", "1", "new.jpg");

        await Import([file], coverUrl: "https://cover.test/1.jpg");

        Assert.Equal(["new.jpg"], Pages("Demo Vol. 1.cbz"));
        Assert.NotNull(file.ImportedPath);
    }

    [Fact]
    public async Task Upgrade_ReplacesTheFile_AlsoIfTheNameChanged()
    {
        WriteArchive(Path.Join(Library, "Old name.cbz"), "old.jpg");
        var file = Download("new.cbz", "1", "new.jpg");
        file.ReplacesPath = "/Manga/Demo/Old name.cbz";

        await Import(file);

        Assert.Equal(["Demo Vol. 1.cbz"], LibraryFiles());
        Assert.Equal(["new.jpg"], Pages("Demo Vol. 1.cbz"));
        Assert.Equal("/Manga/Demo/Demo Vol. 1.cbz", file.ImportedPath);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DamagedOrEmptyDownload_KeepsTheOldFile_AndImportsTheOthers(bool damaged)
    {
        WriteArchive(Path.Join(Library, "Demo Vol. 1.cbz"), "old.jpg");
        var bad = Download("bad.cbz", "1", "readme.txt");
        bad.ReplacesPath = "/Manga/Demo/Demo Vol. 1.cbz";
        if (damaged) await File.WriteAllTextAsync(Path.Join(_root, "downloads", "bad.cbz"), "not an archive");
        var good = Download("good.cbz", "2", "new.jpg");

        await Assert.ThrowsAnyAsync<Exception>(() => Import(bad, good));

        Assert.Equal(["Demo Vol. 1.cbz", "Demo Vol. 2.cbz"], LibraryFiles());
        Assert.Equal(["old.jpg"], Pages("Demo Vol. 1.cbz"));
        Assert.Null(bad.ImportedPath);
        Assert.NotNull(good.ImportedPath);
    }

    [Theory]
    [InlineData(false, "old.jpg")]
    [InlineData(true, "new.jpg")]
    public async Task NoLongerBetter_IsSkipped_UnlessPickedByHand(bool pickedByHand, string page)
    {
        _upgradeService.MayReplace(default, default!, default!, default).ReturnsForAnyArgs(false);
        WriteArchive(Path.Join(Library, "Demo Vol. 1.cbz"), "old.jpg");
        var file = Download("new.cbz", "1", "new.jpg");
        file.PickedByHand = pickedByHand;

        await Import(file);

        Assert.Equal([page], Pages("Demo Vol. 1.cbz"));
        Assert.True(file.Processed);
        Assert.Equal(pickedByHand, file.ImportedPath != null);
    }

    [Theory]
    [InlineData("config/downloads")]
    [InlineData("/somewhere/else")]
    public async Task Torrent_IsImportedFromWhereTheClientSavedIt(string configuredDownloadDir)
    {
        var file = Download("new.cbz", "1", "new.jpg");

        await Import([file], configuredDownloadDir, fromTorrent: true);

        Assert.Equal(["new.jpg"], Pages("Demo Vol. 1.cbz"));
        Assert.NotNull(file.ImportedPath);
    }

    [Fact]
    public async Task OtherContent_WithLeadingSlash_StaysRelativeToTheDownloadDir()
    {
        Directory.CreateDirectory(Path.Join(_root, "downloads", "Manga"));
        var file = Download("Manga/new.cbz", "1", "new.jpg");
        file.FullPath = "new.cbz";

        await Import([file], contentDownloadDir: "/Manga");

        Assert.Equal(["new.jpg"], Pages("Demo Vol. 1.cbz"));
    }

    private Task Import(params DownloadFile[] files) => Import(files, null);

    private async Task Import(DownloadFile[] files, string? configuredDownloadDir = null, string? contentDownloadDir = null, bool fromTorrent = false, string? coverUrl = null)
    {
        var downloads = Path.Join(_root, "downloads");
        var fileSystem = new FileSystem();
        var parserService = new ParserService();

        var metadata = new MetadataBag();
        var externalDownload = new ExternalDownload
        {
            Id = Guid.NewGuid(),
            ExternalId = "a",
            Title = "Demo",
            Provider = Provider.Nyaa,
            BaseDir = "Manga",
            Metadata = metadata,
            State = ContentState.Cleanup,
            Files = [.. files],
            AcquiredReleaseId = Guid.NewGuid(),
        };
        metadata.SetKey(RequestConstants.ExternalDownloadId, externalDownload.Id);
        metadata.SetKey(RequestConstants.TitleOverride, "Demo");

        var unitOfWork = Substitute.For<IUnitOfWork>();
        unitOfWork.ExternalDownloadRepository.GetById(externalDownload.Id, Arg.Any<CancellationToken>()).Returns(externalDownload);
        unitOfWork.SettingsRepository.GetPreferencesAsync().Returns(new Preferences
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

        var settingsService = Substitute.For<ISettingsService>();
        settingsService.GetSettingAsync(ServerSettingKeys.DownloadDir, Arg.Any<CancellationToken>()).Returns(configuredDownloadDir ?? downloads);

        var content = Substitute.For<IContent>();
        content.Title.Returns("Demo");
        content.DownloadDir.Returns(contentDownloadDir ?? downloads);
        content.Request.Returns(new DownloadRequestDto
        {
            Provider = Provider.Nyaa,
            Id = "a",
            BaseDir = "Manga",
            TempTitle = "Demo",
            Metadata = metadata,
        });

        var imageService = Substitute.For<IImageService>();
        imageService.Convert(default!, default, default!, default!, default)
            .ReturnsForAnyArgs(c => c.ArgAt<Stream>(0).CopyToAsync(c.ArgAt<Stream>(2)));

        var metadataResolver = Substitute.For<IMetadataResolver>();
        if (coverUrl != null)
        {
            metadata.SetKey(RequestConstants.IncludeCover, true);
            metadataResolver.ResolveSeriesAsync(default, default!, default).ReturnsForAnyArgs(new Series
            {
                Id = "a",
                Title = "Demo",
                Summary = "",
                CoverUrl = coverUrl,
                Status = PublicationStatus.Ongoing,
                Tags = [],
                People = [],
                Links = [],
                Chapters = [],
            });
        }

        var service = new RawFileCleanupService(Substitute.For<ILogger<RawFileCleanupService>>(), _namingService, parserService, fileSystem,
            Substitute.For<IMetadataService>(), new ApplicationConfiguration { BaseDir = Path.Join(_root, "library") }, settingsService, unitOfWork,
            [new ArchiveFormatHandler(Substitute.For<ILogger<ArchiveFormatHandler>>(), fileSystem, imageService, parserService, new HttpClient(new NotFoundHandler()))],
            metadataResolver, Substitute.For<IMessageService>(), _upgradeService);

        await service.CleanupAsync(fromTorrent
            ? new ExternalDownloadContent(externalDownload, new TorrentInfo { Hash = "a", SavePath = downloads })
            : content);
    }

    private sealed class NotFoundHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
    }

    private DownloadFile Download(string name, string volume, string entry)
    {
        WriteArchive(Path.Join(_root, "downloads", name), entry);

        return new DownloadFile
        {
            FileName = name,
            FullPath = name,
            FileSize = 1,
            VolumeMarker = volume,
            ChapterMarker = string.Empty,
            Selected = true,
        };
    }

    private static void WriteArchive(string path, string entry)
    {
        using var archive = ZipFile.Open(path, ZipArchiveMode.Create);
        using var writer = new StreamWriter(archive.CreateEntry(entry).Open());
        writer.Write("content");
    }

    private string[] LibraryFiles() => Directory.GetFiles(Library).Select(f => Path.GetFileName(f)).Order().ToArray();

    private string[] Pages(string name)
    {
        using var archive = ZipFile.OpenRead(Path.Join(Library, name));
        return archive.Entries.Select(e => e.Name).Where(n => n != "ComicInfo.xml").ToArray();
    }
}
