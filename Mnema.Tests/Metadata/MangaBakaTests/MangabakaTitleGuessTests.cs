using System.Linq;
using System.Collections.Generic;
using Mnema.Metadata.Mangabaka;
using Mnema.Models.Enums;

namespace Mnema.Tests.Metadata.MangaBakaTests;

public class MangabakaTitleGuessTests
{
    private static MangabakaSeries Series(int id, string title, MangabakaType type = MangabakaType.Manga,
        string? romanized = null, params string[] otherTitles)
    {
        var titles = new List<MangabakaTitle> { new() { Language = "en", Title = title, Traits = [] } };
        titles.AddRange(otherTitles.Select(t => new MangabakaTitle { Language = "ja", Title = t, Traits = [] }));

        return new MangabakaSeries { Id = id, Titles = titles, RomanizedTitle = romanized, Type = type };
    }

    [Fact]
    public void ExactTitle_IsMatched()
    {
        var result = MangabakaMetadataService.PickExactTitleMatch([Series(1, "Spice and Wolf")], "Spice and Wolf", null);

        Assert.Equal(1, result);
    }

    [Theory]
    [InlineData("spice and wolf")]
    [InlineData("SPICE AND WOLF")]
    [InlineData("Spice, and Wolf.")]
    [InlineData("  Spice-and-Wolf ")]
    public void CaseAndPunctuationAreIgnored(string title)
    {
        Assert.Equal(1, MangabakaMetadataService.PickExactTitleMatch([Series(1, "Spice and Wolf")], title, null));
    }

    [Fact]
    public void AnyLanguageMatches()
    {
        var series = Series(1, "Spice and Wolf", otherTitles: "狼と香辛料");

        Assert.Equal(1, MangabakaMetadataService.PickExactTitleMatch([series], "狼と香辛料", null));
    }

    [Fact]
    public void RomanizedTitleMatches()
    {
        var series = Series(1, "Spice and Wolf", romanized: "Ookami to Koushinryou");

        Assert.Equal(1, MangabakaMetadataService.PickExactTitleMatch([series], "Ookami to Koushinryou", null));
    }

    [Theory]
    [InlineData("Spice")]
    [InlineData("Spice and Wolf Vol 2")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("!!!")]
    public void PartialOrEmptyTitles_DoNotMatch(string title)
    {
        Assert.Null(MangabakaMetadataService.PickExactTitleMatch([Series(1, "Spice and Wolf")], title, null));
    }

    [Fact]
    public void OnlyTheExactSeriesOfSimilarOnesMatches()
    {
        var candidates = new[] { Series(1, "Spice and Wolf: Another"), Series(2, "Spice and Wolf"), Series(3, "Spice") };

        Assert.Equal(2, MangabakaMetadataService.PickExactTitleMatch(candidates, "Spice and Wolf", null));
    }

    [Fact]
    public void AmbiguousTitles_DoNotMatch()
    {
        var candidates = new[] { Series(1, "Overlord"), Series(2, "Overlord", MangabakaType.Novel) };

        Assert.Null(MangabakaMetadataService.PickExactTitleMatch(candidates, "Overlord", null));
    }

    [Theory]
    [InlineData(ContentFormat.Manga, 1)]
    [InlineData(ContentFormat.LightNovel, 2)]
    public void AmbiguousTitles_AreNarrowedByContentFormat(ContentFormat format, int expected)
    {
        var candidates = new[] { Series(1, "Overlord"), Series(2, "Overlord", MangabakaType.Novel) };

        Assert.Equal(expected, MangabakaMetadataService.PickExactTitleMatch(candidates, "Overlord", format));
    }

    [Fact]
    public void AmbiguousTitles_StillAmbiguousWithinAContentFormat()
    {
        var candidates = new[] { Series(1, "Overlord"), Series(2, "Overlord", MangabakaType.Manhwa) };

        Assert.Null(MangabakaMetadataService.PickExactTitleMatch(candidates, "Overlord", ContentFormat.Manga));
    }

    [Fact]
    public void NoCandidates_NoMatch()
    {
        Assert.Null(MangabakaMetadataService.PickExactTitleMatch([], "Overlord", null));
    }
}
