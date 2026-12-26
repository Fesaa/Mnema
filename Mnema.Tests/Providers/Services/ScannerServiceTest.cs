using System;
using System.IO;
using System.IO.Abstractions;
using System.Net.Http;
using System.Threading;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using Mnema.API.Content.Parsing;
using Mnema.API.Data;
using Mnema.API.Metadata;
using Mnema.API.Notifications;
using Mnema.Models.Enums;
using Mnema.Models.External;
using Mnema.Models.Internal;
using Mnema.Providers.Services;
using Mnema.Services;
using Mnema.Tests.Common;
using NSubstitute;

namespace Mnema.Tests.Providers.Services;

public class ScannerServiceTest: IDisposable
{
    private readonly string _baseDir = Path.Join(Path.GetTempPath(), "mnema-scanner-" + Guid.NewGuid());

    public ScannerServiceTest()
    {
        Directory.CreateDirectory(_baseDir);
    }

    [Fact]
    public void ScanDirectory_FindsFilesInSubdirectories()
    {
        var seriesDir = Path.Join(_baseDir, "Series");
        var volumeDir = Path.Join(seriesDir, "Vol. 1");
        Directory.CreateDirectory(volumeDir);

        File.WriteAllText(Path.Join(seriesDir, "Vol. 2.cbz"), string.Empty);
        File.WriteAllText(Path.Join(volumeDir, "Vol. 1.cbz"), string.Empty);

        var scanner = CreateScanner();

        var contents = scanner.ScanDirectory("Series", ContentFormat.Manga, Format.Archive, CancellationToken.None);

        Assert.Equal(2, contents.Count);
    }

    private const string LibgenName =
        "[Tales of Inthya 5 - Tales of Inthya 5] Daughter of the Moon{Effie Calvin,}(2020, NineStar Press){6667311} libgen.li.epub";

    [Fact]
    public void ParseContent_VolumeFromMetadata_DoesNotParseChapterFromFileName()
    {
        var scanner = CreateScanner(new ComicInfo { Series = "Tales of Inthya", Volume = "5" });

        var content = scanner.ParseContent(Path.Join(_baseDir, LibgenName), ContentFormat.Book);

        Assert.Equal("5", content.Volume);
        Assert.Equal(string.Empty, content.Chapter);
    }

    [Fact]
    public void ParseContent_ChapterFromMetadata_IsKept()
    {
        var scanner = CreateScanner(new ComicInfo { Series = "Series", Volume = "2", Number = "12" });

        var content = scanner.ParseContent(Path.Join(_baseDir, "Series Vol. 2 Ch. 12.cbz"), ContentFormat.Manga);

        Assert.Equal("2", content.Volume);
        Assert.Equal("12", content.Chapter);
    }

    [Fact]
    public void ParseContent_NoVolumeInMetadata_ParsesChapterFromFileName()
    {
        var scanner = CreateScanner(new ComicInfo { Series = "Series" });

        var content = scanner.ParseContent(Path.Join(_baseDir, "Series Vol. 2 Ch. 12.cbz"), ContentFormat.Manga);

        Assert.Equal("2", content.Volume);
        Assert.Equal("12", content.Chapter);
    }

    [Fact]
    public void ParseContent_NoMetadata_StillParsesBothFromFileName()
    {
        var scanner = CreateScanner();

        var content = scanner.ParseContent(Path.Join(_baseDir, LibgenName), ContentFormat.Book);

        // Unchanged behaviour without metadata, the chapter is still picked up from the file name
        Assert.Equal("5", content.Volume);
        Assert.Equal("5", content.Chapter);
    }

    private ScannerService CreateScanner(ComicInfo? comicInfo = null)
    {
        var metadataService = Substitute.For<IMetadataService>();
        metadataService.ParseComicInfoFromFile(Arg.Any<string>()).Returns(comicInfo);

        return new ScannerService(
            Substitute.For<ILogger<ScannerService>>(),
            new FileSystem(),
            new ParserService(),
            new ApplicationConfiguration { BaseDir = _baseDir },
            Substitute.For<IHttpClientFactory>(),
            Substitute.For<IDistributedCache>(),
            metadataService
        );
    }

    public void Dispose()
    {
        if (Directory.Exists(_baseDir))
        {
            Directory.Delete(_baseDir, true);
        }

        GC.SuppressFinalize(this);
    }
}
