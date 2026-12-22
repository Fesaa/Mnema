using System.Linq;
using Lucene.Net.Documents;
using Lucene.Net.Documents.Extensions;
using Lucene.Net.Index;
using Lucene.Net.Search;
using Lucene.Net.Store;
using System.Collections.Generic;
using Mnema.Metadata.Mangabaka;
using Mnema.Models.DTOs.External;
using Mnema.Models.Enums;

namespace Mnema.Tests.Metadata.MangaBakaTests;

public class MangabakaTitleGuessTests
{
    private static MangabakaSeries Series(int id, string title, MangabakaType type = MangabakaType.Manga,
        string? romanized = null, params string[] otherTitles)
    {
        var titles = new List<MangabakaTitle> { new() { Language = "en", Title = title, Traits = [] } };
        titles.AddRange(otherTitles.Select(t => new MangabakaTitle { Language = "ja", Title = t, Traits = [] }));

        if (romanized != null)
            titles.Add(new MangabakaTitle { Language = "ja-Latn", Title = romanized });

        return new MangabakaSeries { Id = id, Titles = titles, Type = type };
    }

    [Fact]
    public void ExactTitle_IsMatched()
    {
        var result = MangabakaMetadataService.PickExactTitleMatch([Series(1, "Spice and Wolf")], "Spice and Wolf");

        Assert.Equal(1, result);
    }

    [Theory]
    [InlineData("spice and wolf")]
    [InlineData("SPICE AND WOLF")]
    [InlineData("Spice, and Wolf.")]
    [InlineData("  Spice-and-Wolf ")]
    public void CaseAndPunctuationAreIgnored(string title)
    {
        Assert.Equal(1, MangabakaMetadataService.PickExactTitleMatch([Series(1, "Spice and Wolf")], title));
    }

    [Fact]
    public void AnyLanguageMatches()
    {
        var series = Series(1, "Spice and Wolf", otherTitles: "狼と香辛料");

        Assert.Equal(1, MangabakaMetadataService.PickExactTitleMatch([series], "狼と香辛料"));
    }

    [Fact]
    public void RomanizedTitleMatches()
    {
        var series = Series(1, "Spice and Wolf", romanized: "Ookami to Koushinryou");

        Assert.Equal(1, MangabakaMetadataService.PickExactTitleMatch([series], "Ookami to Koushinryou"));
    }

    [Theory]
    [InlineData("Spice")]
    [InlineData("Spice and Wolf Vol 2")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("!!!")]
    public void PartialOrEmptyTitles_DoNotMatch(string title)
    {
        Assert.Null(MangabakaMetadataService.PickExactTitleMatch([Series(1, "Spice and Wolf")], title));
    }

    [Fact]
    public void OnlyTheExactSeriesOfSimilarOnesMatches()
    {
        var candidates = new[] { Series(1, "Spice and Wolf: Another"), Series(2, "Spice and Wolf"), Series(3, "Spice") };

        Assert.Equal(2, MangabakaMetadataService.PickExactTitleMatch(candidates, "Spice and Wolf"));
    }

    [Fact]
    public void AmbiguousTitles_DoNotMatch()
    {
        var candidates = new[] { Series(1, "Overlord"), Series(2, "Overlord", MangabakaType.Novel) };

        Assert.Null(MangabakaMetadataService.PickExactTitleMatch(candidates, "Overlord"));
    }

    [Fact]
    public void NoCandidates_NoMatch()
    {
        Assert.Null(MangabakaMetadataService.PickExactTitleMatch([], "Overlord"));
    }

    [Theory]
    [InlineData(ContentFormat.Manga, new[] { 1, 3, 4, 5 })]
    [InlineData(ContentFormat.Comic, new[] { 1, 3, 4, 5 })]
    [InlineData(ContentFormat.LightNovel, new[] { 2, 3, 4 })]
    [InlineData(ContentFormat.Book, new[] { 2, 3, 4 })]
    [InlineData(null, new[] { 1, 2, 3, 4, 5 })]
    public void SearchQuery_OnlyMatchesTypesCompatibleWithTheContentFormat(ContentFormat? format, int[] expected)
    {
        using var dir = new RAMDirectory();
        var analyzer = MangabakaFields.PerFieldAnalyzer();

        using (var writer = new IndexWriter(dir, new IndexWriterConfig(MangabakaScheduler.Version, analyzer)))
        {
            (int Id, string Type)[] docs = [(1, "manga"), (2, "novel"), (3, "other"), (4, "oel"), (5, "manhwa")];
            foreach (var (id, type) in docs)
            {
                var document = new Document
                {
                    new StringField(MangabakaFields.Id, id.ToString(), Field.Store.YES),
                    new StringField(MangabakaFields.Type, type, Field.Store.NO),
                };
                document.AddTextField(MangabakaFields.Title, "Overlord", Field.Store.NO);

                writer.AddDocument(document);
            }

            // Another series, never a match
            var other = new Document { new StringField(MangabakaFields.Id, "6", Field.Store.YES), new StringField(MangabakaFields.Type, "manga", Field.Store.NO) };
            other.AddTextField(MangabakaFields.Title, "Spice and Wolf", Field.Store.NO);
            writer.AddDocument(other);

            writer.Commit();
        }

        using var reader = DirectoryReader.Open(dir);
        var searcher = new IndexSearcher(reader);

        var query = MangabakaMetadataService.BuildSearchQuery(MangabakaMetadataService.CreateParser(), new MetadataSearchDto("Overlord"), format);
        var found = searcher.Search(query, 10).ScoreDocs
            .Select(d => int.Parse(searcher.Doc(d.Doc).Get(MangabakaFields.Id)))
            .Order();

        Assert.Equal(expected, found);
    }
}
