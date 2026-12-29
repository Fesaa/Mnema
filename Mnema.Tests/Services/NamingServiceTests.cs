using Microsoft.Extensions.Logging;
using Mnema.API.Content.Parsing;
using Mnema.Models.Entities;
using Mnema.Models.Entities.User;
using Mnema.Models.Enums;
using Mnema.Models.Internal;
using Mnema.Models.Publication;
using Mnema.Services;
using NSubstitute;

namespace Mnema.Tests.Services;

public class NamingServiceTests
{

    private readonly INamingService _namingService = new NamingService(
        Substitute.For<ILogger<NamingService>>(),
        new ParserService()
    );

    private Preferences Preferences => new()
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
        ChapterFileFormat = string.Empty,
        OneShotFileFormat = string.Empty,
        BookFileFormat = string.Empty,
        LinkFilters = [],
    };

    [Theory]
    [InlineData("1", "1", "Spice and Wolf Vol. 1 Ch. 0001")]
    [InlineData("1", "", "Spice and Wolf Vol. 1")]
    [InlineData("", "1", "Spice and Wolf Ch. 0001")]
    public void TestDefaultChapterFormatting(string volume, string chapter, string expected)
    {
        var chpt = new Chapter
        {
            Id = string.Empty,
            Title = string.Empty,
            VolumeMarker = volume,
            ChapterMarker = chapter
        };

        var result = _namingService.GetChapterFileName(Preferences, "Spice and Wolf", chpt, ContentFormat.Manga);
        Assert.Equal(expected, result);
    }

    [Fact]
    public void TestChapterTitleFormatting()
    {
        var chpt = new Chapter
        {
            Id = string.Empty,
            Title = "The Beginning",
            VolumeMarker = "1",
            ChapterMarker = "2"
        };

        var pref = Preferences;
        pref.ChapterFileFormat = "{Title}[ Vol. {Volume}][ Ch. {Chapter:#4}][ {ChapterTitle}]";

        var result = _namingService.GetChapterFileName(pref, "Spice and Wolf", chpt, ContentFormat.Manga);

        Assert.Equal("Spice and Wolf Vol. 1 Ch. 0002 The Beginning", result);
    }


    [Theory]
    // Book title repeating the title is left out
    [InlineData("Dune", "1", "Dune", "Dune Vol. 1")]
    [InlineData("Dune", "1", " dune ", "Dune Vol. 1")]
    // Standalone book: a one-shot named like its series
    [InlineData("Daughter of the Moon", "", "Daughter of the Moon", "Daughter of the Moon")]
    public void TestDefaultBookFormatting_BookTitleSameAsTitle(string title, string volume, string bookTitle, string expected)
    {
        var chpt = new Chapter
        {
            Id = string.Empty,
            Title = bookTitle,
            VolumeMarker = volume,
            ChapterMarker = string.Empty,
        };

        Assert.Equal(expected, _namingService.GetChapterFileName(Preferences, title, chpt, ContentFormat.Book));
    }

    [Theory]
    [InlineData("5", "Daughter of the Moon", "Tales of Inthya Vol. 5 - Daughter of the Moon")]
    [InlineData("5", "", "Tales of Inthya Vol. 5")]
    [InlineData("", "Daughter of the Moon", "Tales of Inthya - Daughter of the Moon")]
    public void TestDefaultBookFormatting(string volume, string title, string expected)
    {
        var chpt = new Chapter
        {
            Id = string.Empty,
            Title = title,
            VolumeMarker = volume,
            ChapterMarker = string.Empty,
        };

        var result = _namingService.GetChapterFileName(Preferences, "Tales of Inthya", chpt, ContentFormat.Book);
        Assert.Equal(expected, result);
    }
}
