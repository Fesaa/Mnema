using System.Collections.Generic;
using Mnema.API.Content.Parsing;
using Mnema.Models.Entities.Content;
using Mnema.Models.Enums;
using Mnema.Services;

namespace Mnema.Tests.Services;

public class FileSkipReasonTests
{
    private readonly ParserService _parser = new();

    private static readonly List<MonitoredChapter> Chapters =
    [
        new() { Volume = "1", Chapter = string.Empty, Status = MonitoredChapterStatus.Missing },
        new() { Volume = "2", Chapter = string.Empty, Status = MonitoredChapterStatus.NotMonitored },
    ];

    [Theory]
    [InlineData("Demo Vol. 1.cbz", false, true, null)]
    [InlineData("Demo Vol. 2.cbz", false, true, FileSkipReason.NotMonitored)]
    [InlineData("Demo Vol. 3.cbz", false, true, FileSkipReason.Unmatched)]
    [InlineData("Demo Vol. 3.cbz", false, false, null)]
    [InlineData("Demo Ch. 50.cbz", false, true, FileSkipReason.ChaptersNotAllowed)]
    [InlineData("Demo Ch. 50.cbz", true, true, FileSkipReason.Unmatched)]
    public void GetSkipReason(string fileName, bool allowChapters, bool ignoreNonMatched, FileSkipReason? expected)
    {
        var file = _parser.FullParse(fileName, ContentFormat.Manga);

        Assert.Equal(expected, _parser.GetSkipReason(Chapters, file, allowChapters, ignoreNonMatched));
    }

    [Fact]
    public void GetSkipReason_WithoutKnownChapters_NeverUnmatched()
    {
        var file = _parser.FullParse("Demo Vol. 3.cbz", ContentFormat.Manga);

        Assert.Null(_parser.GetSkipReason(new List<MonitoredChapter>(), file, false, true));
    }
}
