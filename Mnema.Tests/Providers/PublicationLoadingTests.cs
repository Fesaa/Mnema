using System.IO.Abstractions;
using System.Net.Http;
using System.Threading;
using JetBrains.Annotations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Mnema.API.Connections;
using Mnema.API.Content.Downloads;
using Mnema.API.Content.Parsing;
using Mnema.API.Content.Providers;
using Mnema.API.Content.Publication;
using Mnema.API.Content.Scanning;
using Mnema.API.Data;
using Mnema.API.Images;
using Mnema.API.Metadata;
using Mnema.API.Notifications;
using Mnema.API.Settings;
using Mnema.Common;
using Mnema.Models.DTOs.Content;
using Mnema.Models.Entities;
using Mnema.Models.Entities.User;
using Mnema.Models.Enums;
using Mnema.Models.Internal;
using Mnema.Models.Publication;
using Mnema.Providers.Managers.Publication;
using Mnema.Services;
using Mnema.Tests.Common;
using NSubstitute;

namespace Mnema.Tests.Providers;

[TestSubject(typeof(Publication))]
public class PublicationLoadingTests
{

    private DownloadRequestDto CreateRequest()
    {
        return new DownloadRequestDto
        {
            Provider = Provider.Mangadex,
            Id = "e3fa25bc-23eb-46c3-af17-36ec9200456e",
            BaseDir = "Manga",
            TempTitle = "Contract Sisters",
            Metadata = new MetadataBag(),
        };
    }

    private (Publication, IServiceScope) CreateSut(Provider provider, DownloadRequestDto request)
    {
        var col = new ServiceCollection();
        col.AddSingleton(new ApplicationConfiguration());
        col.AddSingleton(TestMetrics.Download());
        col.AddScoped<ILogger<Publication>>(_ => Substitute.For<ILogger<Publication>>());
        col.AddScoped<IConnectionService>(_ => Substitute.For<IConnectionService>());
        col.AddScoped<IFileSystem>(_ => Substitute.For<IFileSystem>());
        col.AddScoped<IMessageService>(_ => Substitute.For<IMessageService>());
        col.AddKeyedScoped<IContentManager>(provider, (_, _) => Substitute.For<IPublicationManager>());
        col.AddKeyedScoped<IRepository>(provider, (_, _) => Substitute.For<IRepository>());
        col.AddScoped<IHttpClientFactory>(_ => Substitute.For<IHttpClientFactory>());
        col.AddScoped<ISettingsService>(_ => Substitute.For<ISettingsService>());
        col.AddScoped<IUnitOfWork>(_ => Substitute.For<IUnitOfWork>());
        col.AddScoped<IScannerService>(_ => Substitute.For<IScannerService>());
        col.AddScoped<IImageService>(_ => Substitute.For<IImageService>());
        col.AddScoped<IMetadataService>(_ => Substitute.For<IMetadataService>());
        col.AddScoped<INamingService>(_ => new NamingService(Substitute.For<ILogger<NamingService>>(), new ParserService()));
        col.AddKeyedScoped<IIoHandler>(provider, (_,_) => Substitute.For<IIoHandler>());
        col.AddScoped<IMetadataResolver>(_ => Substitute.For<IMetadataResolver>());
        col.AddScoped<IParserService>(_ => new ParserService());

        var scope = col.BuildServiceProvider().CreateScope();

        var pub = new Publication(scope, provider, request, string.Empty)
        {
            Series = new Series
            {
                Id = "e3fa25bc-23eb-46c3-af17-36ec9200456e/",
                Title = "Contract Sisters",
                Summary = "",
                Status = PublicationStatus.Ongoing,
                Tags = [],
                People = [],
                Links = [],
                Chapters = []
            },
            Preferences = new Preferences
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
            }
        };

        return (pub, scope);
    }

    [Fact]
    public void FilterAlreadyDownloadedContent_SkipsLockedChapters()
    {
        var (pub, scope) = CreateSut(Provider.Mangadex, CreateRequest());
        using var _ = scope;

        pub.Series!.Chapters =
        [
            new Chapter { Id = "1", Title = string.Empty, VolumeMarker = string.Empty, ChapterMarker = "1" },
            new Chapter { Id = "2", Title = string.Empty, VolumeMarker = string.Empty, ChapterMarker = "2", IsLocked = true },
        ];
        scope.ServiceProvider.GetRequiredService<IScannerService>()
            .ScanDirectory(Arg.Any<string>(), Arg.Any<ContentFormat>(), Arg.Any<Format>(), Arg.Any<CancellationToken>())
            .Returns([]);

        pub.FilterAlreadyDownloadedContent(CancellationToken.None);

        Assert.Equal(["1"], pub.QueuedChapters);
    }

    [Fact]
    public void TestFindsVolumeFiles()
    {
        var (pub, scope) = CreateSut(Provider.Mangadex, CreateRequest());

        var scanner = scope.ServiceProvider.GetRequiredService<IScannerService>();

        scanner.ScanDirectory(
                Arg.Any<string>(),
                Arg.Any<ContentFormat>(),
                Arg.Any<Format>(),
                Arg.Any<CancellationToken>())
            .ReturnsForAnyArgs([
                new OnDiskContent
                {
                    FileName = "Contract Sisters Vol. 1.cbz",
                    Volume = "1",
                    Chapter = string.Empty,
                }
            ]);

        pub.Series!.Chapters.Add(new Chapter
        {
            Id = "myId",
            Title = string.Empty,
            VolumeMarker = "1",
            ChapterMarker = "2",
            Tags = [],
            People = [],
            TranslationGroups = []
        });


        pub.FilterAlreadyDownloadedContent(CancellationToken.None);

        Assert.Empty(pub.QueuedChapters);
    }

    [Fact]
    public void TestVolumeChanges()
    {
        var (pub, scope) = CreateSut(Provider.Mangadex, CreateRequest());

        var scanner = scope.ServiceProvider.GetRequiredService<IScannerService>();

        scanner.ScanDirectory(
                Arg.Any<string>(),
                Arg.Any<ContentFormat>(),
                Arg.Any<Format>(),
                Arg.Any<CancellationToken>())
            .ReturnsForAnyArgs([
                new OnDiskContent
                {
                    Path = "Contract Sisters Ch. 5.cbz",
                    Volume = string.Empty,
                    Chapter = "5",
                },
                new OnDiskContent
                {
                    Path = "Contract Sisters Vol. 1 Ch. 4.cbz",
                    Volume = "1",
                    Chapter = "4",
                }
            ]);

        pub.Series!.Chapters.Add(new Chapter
        {
            Id = "myId",
            Title = string.Empty,
            VolumeMarker = "1",
            ChapterMarker = "5",
            Tags = [],
            People = [],
            TranslationGroups = []
        });
        pub.Series!.Chapters.Add(new Chapter
        {
            Id = "myI2",
            Title = string.Empty,
            VolumeMarker = "1",
            ChapterMarker = "4",
            Tags = [],
            People = [],
            TranslationGroups = []
        });

        pub.FilterAlreadyDownloadedContent(CancellationToken.None);

        Assert.Single(pub.QueuedChapters);
        Assert.Single(pub.ToRemovePaths);
    }

    [Fact]
    public void TestSkipsChaptersNotFromUpstream()
    {
        var (pub, scope) = CreateSut(Provider.Mangadex, CreateRequest());

        var scanner = scope.ServiceProvider.GetRequiredService<IScannerService>();
        scanner.ScanDirectory(
                Arg.Any<string>(),
                Arg.Any<ContentFormat>(),
                Arg.Any<Format>(),
                Arg.Any<CancellationToken>())
            .ReturnsForAnyArgs([]);

        pub.Series!.Chapters.Add(new Chapter
        {
            Id = "metadata-chapter",
            Title = string.Empty,
            VolumeMarker = "1",
            ChapterMarker = "1",
            MetadataProvider = MetadataProvider.Hardcover,
            Tags = [],
            People = [],
            TranslationGroups = []
        });

        pub.Series!.Chapters.Add(new Chapter
        {
            Id = "upstream-chapter",
            Title = string.Empty,
            VolumeMarker = "2",
            ChapterMarker = "1",
            MetadataProvider = MetadataProvider.Upstream,
            Tags = [],
            People = [],
            TranslationGroups = []
        });

        pub.Series!.Chapters.Add(new Chapter
        {
            Id = "legacy-chapter",
            Title = string.Empty,
            VolumeMarker = "3",
            ChapterMarker = "1",
            Tags = [],
            People = [],
            TranslationGroups = []
        });

        pub.FilterAlreadyDownloadedContent(CancellationToken.None);

        Assert.Equal(2, pub.QueuedChapters.Count);
        Assert.Contains("upstream-chapter", pub.QueuedChapters);
        Assert.Contains("legacy-chapter", pub.QueuedChapters);
        Assert.DoesNotContain("metadata-chapter", pub.QueuedChapters);
    }
}
