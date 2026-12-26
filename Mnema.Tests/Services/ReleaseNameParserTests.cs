using Mnema.Models.Enums;
using Mnema.Services.Parsing;

namespace Mnema.Tests.Services;

public class ReleaseNameParserTests
{
    private readonly ReleaseNameParser _parser = new();

    [Theory]
    [InlineData("Futari Switch v01-03 (2025-2026) (Digital) (1r0n, Rillant)", "1r0n|Rillant", ReleaseSource.Digital)]
    [InlineData("A Pen, Handcuffs, and a Common-Law Marriage (Digital) (Weebus + Oak)", "Weebus|Oak", ReleaseSource.Digital)]
    [InlineData("At Home with a Girl in Her Cute Pajamas 001-014 as v01-03 (Digital-Compilation) (Oak-JXL) [JPEG-XL] [Completed]", "Oak", ReleaseSource.DigitalCompilation)]
    [InlineData("Charlotte - The Tale of a Castle Maid 001-024 as v01-04 (Digital-Compilations) (Oak-JXL) [JPEG-XL] [Completed]", "Oak", ReleaseSource.DigitalCompilation)]
    [InlineData("Doomed as the Villainous Noble 001-007 as v01-02 (Digital-Compilation) (Oak-AVIF)", "Oak", ReleaseSource.DigitalCompilation)]
    [InlineData("A Reincarnated Witch Spells Doom v01 (Digital-Compilation) (Oak-PNG4).cbz", "Oak", ReleaseSource.DigitalCompilation)]
    [InlineData("The Executed Sage 001-064 as v01-16 (Digital-compilation) (UP!) (Oak-JXL) [JPEG-XL]", "Oak", ReleaseSource.DigitalCompilation)]
    [InlineData("Betrothed to My Sister's Ex [Seven Seas] [Stick]", "Stick", ReleaseSource.Unknown)]
    [InlineData("Didn't I Say to Make My Abilities Average in the Next Life! v01-v21 [Airship]", "Airship", ReleaseSource.Unknown)]
    [InlineData("Search and Destroy (2024-2025) (Digital) (XRA-Empire)", "XRA-Empire", ReleaseSource.Digital)]
    [InlineData("Some Series v01 (Digital) (kaOak)", "kaOak", ReleaseSource.Digital)]
    [InlineData("(Partial) Weekly K Manga Chapter Updates - Week 24 2026 (Digital) (The K-Team)", "The K-Team", ReleaseSource.Digital)]
    [InlineData("[aumakua] Kumo desu ga nani ka 81-2", "aumakua", ReleaseSource.Unknown)]
    [InlineData("The Villainess's Guide to (Not) Falling in Love v01.cbz", "", ReleaseSource.Unknown)]
    [InlineData("I Got My Wish and Reincarnated as the Villainess (Last Boss)! 093 (2026) (Digital) (oan).cbz", "oan", ReleaseSource.Digital)]
    [InlineData("Some Series v01 JXL.cbz", "", ReleaseSource.Unknown)]
    [InlineData("Dandadan 256", "", ReleaseSource.Unknown)]
    [InlineData("Predator Witches v01 [Audiobook] [Seven Seas Siren] [Stick & Oak] ", "Stick|Oak", ReleaseSource.Unknown)]
    [InlineData("Sora & Haena! v01 (2026) (Digital) (nao)", "nao", ReleaseSource.Digital)]
    public void Parse(string name, string groups, ReleaseSource source)
    {
        var result = _parser.Parse(name);

        Assert.Equal(groups, string.Join('|', result.Groups));
        Assert.Equal(source, result.Source);
    }

    [Theory]
    [InlineData("Alpha 012 (2026) (Digital) (Aquila).cbz", "Weekly K Manga Chapter Updates - Week 51 2026 (Digital) (The K-Team)", "Aquila")]
    [InlineData("Some Series v01.cbz", "Some Series 001-010 as v01-02 (Digital) (Oak-JXL)", "Oak")]
    [InlineData("Some Series v01 (Ushi).cbz", "Some Series v01-22 (Digital) (1r0n, Anon, Ushi)", "Ushi")]
    public void ParseFile_PrefersTheFileName(string fileName, string title, string groups)
    {
        var result = _parser.ParseFile(fileName, title);

        Assert.Equal(groups, string.Join('|', result.Groups));
        Assert.Equal(ReleaseSource.Digital, result.Source);
    }
}
