using Mnema.Models.Entities.Content;
using System.Collections.Generic;
using Mnema.API.Content.Parsing;
using Mnema.Models.Enums;
using Mnema.Models.Publication;
using Mnema.Services;

namespace Mnema.Tests.Services;

/// <summary>
/// This class should only contain test cases for which Mnema difference from Kavita. The rest is tested in Kavita
/// </summary>
public class ParserServiceTests
{

    private readonly IParserService _parserService = new ParserService();

    [Theory]
    [InlineData(" Escape from the Seventh Night 001-005 as v01 (Digital-Compilation) (Oak)", "Escape from the Seventh Night")]
    [InlineData("The Executioner and Her Way of Life [Yen Press] [Stick]", "The Executioner and Her Way of Life")]
    [InlineData("The Executioner and Her Way of Life [Yen Press] [Stick].epub", "The Executioner and Her Way of Life")]
    [InlineData("The Long Summer of August.rar", "The Long Summer of August")]
    [InlineData("Hippos_the_Great [Digital]", "Hippos the Great")]
    [InlineData("[Yen Press] [Stick]", "")]
    public void ParserMangaSeries(string input, string expected)
    {
        var parsedSeries = _parserService.ParseSeries(input, ContentFormat.Manga);
        Assert.Equal(expected, parsedSeries);
    }

    [Theory]
    [InlineData("", "")]
    [InlineData("-100000", "-100000")]
    public void FindMatch_NoMarkers_MatchesSingleOneShot(string volume, string chapter)
    {
        var book = CreateChapter("", "");

        Assert.Same(book, _parserService.FindMatch([book], CreateChapter(volume, chapter)));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("1")]
    public void FindMatch_NoMarkers_MatchesTheOnlyVolume(string volume)
    {
        var book = CreateChapter(volume, "");

        Assert.Same(book, _parserService.FindMatch([book], CreateChapter("", "")));
    }

    [Theory]
    [InlineData("2", "")]
    [InlineData("0", "1")]
    [InlineData("1", "1")]
    [InlineData("", "1")]
    public void FindMatch_NoMarkers_DoesNotMatchOtherSingleEntries(string volume, string chapter)
    {
        Assert.Null(_parserService.FindMatch([CreateChapter(volume, chapter)], CreateChapter("", "")));
    }

    [Fact]
    public void FindMatch_NoMarkers_DoesNotMatchTheFirstOfSeveralVolumes()
    {
        Assert.Null(_parserService.FindMatch([CreateChapter("1", ""), CreateChapter("2", "")], CreateChapter("", "")));
    }

    [Fact]
    public void FindMatch_NoMarkers_DoesNotMatchWhenSeveralOneShots()
    {
        Assert.Null(_parserService.FindMatch([CreateChapter("", ""), CreateChapter("", "")], CreateChapter("", "")));
    }

    [Fact]
    public void FindMatch_MatchesChapterInRange()
    {
        var file = new OnDiskContent { Volume = "1", Chapter = "1-10" };
        var chapter = CreateChapter("1", "5");

        var match = _parserService.FindMatch(new List<OnDiskContent> { file }, chapter);

        Assert.Same(file, match);
    }

    [Fact]
    public void FindMatch_DoesNotMatchChapterOutsideRange()
    {
        var file = new OnDiskContent { Volume = "1", Chapter = "1-10" };
        var chapter = CreateChapter("1", "11");

        var match = _parserService.FindMatch(new List<OnDiskContent> { file }, chapter);

        Assert.Null(match);
    }

    [Fact]
    public void FindMatch_DoesNotMatchRangeFromAnotherVolume()
    {
        var file = new OnDiskContent { Volume = "1", Chapter = "1-10" };
        var chapter = CreateChapter("2", "5");

        var match = _parserService.FindMatch(new List<OnDiskContent> { file }, chapter);

        Assert.Null(match);
    }

    [Fact]
    public void FindMatch_MatchesVolumeFileForEveryChapter()
    {
        var file = new OnDiskContent { Volume = "1", Chapter = string.Empty };
        var chapter = CreateChapter("1", "5");

        var match = _parserService.FindMatch(new List<OnDiskContent> { file }, chapter);

        Assert.Same(file, match);
    }

    [Fact]
    public void FindMatch_MatchesFileWithVolumeMarker_ForLooseLeafChapter()
    {
        var file = new OnDiskContent { Volume = "4", Chapter = "16.5" };
        var chapter = CreateChapter(string.Empty, "16.5");

        var match = _parserService.FindMatch(new List<OnDiskContent> { file }, chapter);

        Assert.Same(file, match);
    }

    [Fact]
    public void FindMatch_MatchesLooseLeafFile_ForChapterWithVolume()
    {
        var file = new OnDiskContent { Volume = string.Empty, Chapter = "16.5" };
        var chapter = CreateChapter("4", "16.5");

        var match = _parserService.FindMatch(new List<OnDiskContent> { file }, chapter);

        Assert.Same(file, match);
    }

    [Fact]
    public void FindMatch_PrefersLooseLeafChapter_OverPartialVolumeMatch()
    {
        var looseLeaf = new OnDiskContent { Volume = string.Empty, Chapter = "16.5" };
        var otherChapterInVolume = new OnDiskContent { Volume = "4", Chapter = "16.4" };
        var chapter = CreateChapter("4", "16.5");

        var match = _parserService.FindMatch(new List<OnDiskContent> { otherChapterInVolume, looseLeaf }, chapter);

        Assert.Same(looseLeaf, match);
    }

    [Fact]
    public void FindMatch_DoesNotMatchDifferentNonEmptyVolumes()
    {
        var file = new OnDiskContent { Volume = "5", Chapter = "16.5" };
        var chapter = CreateChapter("4", "16.5");

        var match = _parserService.FindMatch(new List<OnDiskContent> { file }, chapter);

        Assert.Null(match);
    }

    [Fact]
    public void FindMatch_DoesNotMatchAmbiguousVolumeMarkers_ForLooseLeafChapter()
    {
        var files = new List<OnDiskContent>
        {
            new() { Volume = "4", Chapter = "16.5" },
            new() { Volume = "5", Chapter = "16.5" },
        };
        var chapter = CreateChapter(string.Empty, "16.5");

        var match = _parserService.FindMatch(files, chapter);

        Assert.Null(match);
    }

    [Fact]
    public void FindMatch_DoesNotMatchVolumeMarkers_WhenPartialVolumeMatchDisallowed()
    {
        var file = new OnDiskContent { Volume = "4", Chapter = "16.5" };
        var chapter = CreateChapter(string.Empty, "16.5");

        var match = _parserService.FindMatch(new List<OnDiskContent> { file }, chapter, allowPartialVolumeMatch: false);

        Assert.Null(match);
    }

    [Theory]
    [InlineData("[Nevernight chronicle 3 - Nevernight chronicle 3] Darkdawn{Kristoff, Jay}(2019, St. Martin&_039_s Press){96865595} libgen.li.epub", "Nevernight chronicle", "3")]
    [InlineData("[Sãoni Cycle 1 - Sãoni Cycle _1] Two Dark Moons{Avi Silver}(2019, Molewhale Press){98118110} libgen.li.epub", "Sãoni Cycle", "1")]
    [InlineData("[Sãoni Cycle 2 - Sãoni Cycle _2] Three Seeking Stars{Avi Silver}(2021, Molewhale Press){98204570} libgen.li.epub", "Sãoni Cycle", "2")]
    [InlineData("[Tales of Inthya 1 - Tales of Inthya 1] The Queen of Ieflaria{Calvin, Effie}(2018, NineStar Press, LLC){6170438} libgen.li.epub", "Tales of Inthya", "1")]
    [InlineData("[Tales of Inthya 4 - Tales of Inthya 4] The empress of Xytae{Calvin, Effie}(2019, NineStar Press, LLC){6620079} libgen.li.epub", "Tales of Inthya", "4")]
    [InlineData("[Tales of Inthya 5 - Tales of Inthya 5] Daughter of the Moon{Effie Calvin,}(2020, NineStar Press){6667311} libgen.li.epub", "Tales of Inthya", "5")]
    [InlineData("[The Last Binding 1 - The Last Binding 1] A Marvellous Light{Freya Marske}(2021, Tordotcom){96688741} libgen.li.epub", "The Last Binding", "1")]
    [InlineData("[The Last Binding 2 - The Last Binding 2] A Restless Truth{Freya Marske}(Tor Publishing Group){98201857} libgen.li.epub", "The Last Binding", "2")]
    [InlineData("[The Nevernight Chronicle 1 - The Nevernight Chronicle 1] Nevernight{Kristoff, Jay}(2016, Thomas Dunne Books){5606174} libgen.li.epub", "The Nevernight Chronicle", "1")]
    [InlineData("[The Nevernight Chronicle 2 - The Nevernight Chronicle 2] Godsgrave{Kristoff, Jay}(2017, St. Martin’s Press){5922186} libgen.li.epub", "The Nevernight Chronicle", "2")]
    [InlineData("[Catch 22 3 - Catch 22 3] Some Title{Someone}(2001, Publisher){1} libgen.li.epub", "Catch 22", "3")]
    [InlineData("[Series 2.5 - Series 2.5] Interlude{Someone}(2001, Publisher){1} libgen.li.epub", "Series", "2.5")]
    [InlineData("[Dune 1 - Dune 1] Dune{Herbert, Frank}(1965, Chilton){1} libgen.li.epub", "Dune", "1")]
    public void FullParse_Libgen(string input, string expectedSeries, string expectedVolume)
    {
        var result = _parserService.FullParse(input, ContentFormat.Book);

        Assert.Equal(expectedSeries, result.Series[^1]);
        Assert.Equal(expectedVolume, result.VolumeMarker);

        // Books from Hardcover only carry a volume (series position)
        List<Chapter> books = [CreateChapter("1", string.Empty), CreateChapter("2", string.Empty),
            CreateChapter("2.5", string.Empty), CreateChapter("3", string.Empty),
            CreateChapter("4", string.Empty), CreateChapter("5", string.Empty)];
        var match = _parserService.FindMatch(books, result);

        Assert.NotNull(match);
        Assert.Equal(expectedVolume, match.VolumeMarker);
    }

    private static Chapter CreateChapter(string volume, string chapter)
    {
        return new Chapter
        {
            Id = "1",
            Title = string.Empty,
            VolumeMarker = volume,
            ChapterMarker = chapter,
        };
    }

    [Theory]
    [InlineData("3", "", "3", "", true)]
    [InlineData("3", "", "3", "10", true)]
    [InlineData("3", "", "4", "", false)]
    [InlineData("3", "", "", "10", false)]
    [InlineData("3", "10", "3", "", false)]
    [InlineData("3", "10", "3", "11", false)]
    [InlineData("", "10", "3", "10", true)]
    [InlineData("3", "10", "4", "10", false)]
    [InlineData("", "1-5", "", "3", true)]
    [InlineData("", "1-5", "", "2-4", true)]
    [InlineData("", "1-5", "", "4-6", false)]
    [InlineData("", "3", "", "1-5", false)]
    [InlineData("", "", "", "", true)]
    [InlineData("", "", "3", "", false)]
    public void Covers(string volume, string chapter, string otherVolume, string otherChapter, bool covers)
    {
        MonitoredChapter Item(string v, string c) => new() { Volume = v, Chapter = c };

        Assert.Equal(covers, new ParserService().Covers(Item(volume, chapter), Item(otherVolume, otherChapter)));
    }
}
