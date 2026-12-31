using Mnema.Models.Enums;
using Mnema.Services;

namespace Mnema.Tests.Services;

public class GroupedReleaseDetectorTests
{

    [Theory]
    [InlineData("Weekly Viz and ShonenJump Chapter Updates - Week 30+31 2026 (Digital) (Rillant)", true)]
    [InlineData("(Partial) Weekly K Manga Chapter Updates - Week 31 2026 (Digital) (The K-Team)", true)]
    [InlineData("(Partial) Weekly K Manga Chapter Updates - Week 52 2025 (Digital) (Aquileph) - Addendum", true)]
    [InlineData("Monthly Viz Manga & Shonen Jump Volumes Update - July 2026 (Digital) (Rillant)", true)]
    [InlineData("Weekly Alpha Manga Chapter Updates - Week 30 2026 (Digital) (Anon)", true)]
    [InlineData("Weekly Manga UP! Chapter Updates - Week 30 2026 (Digital) (Oak)", true)]
    [InlineData("Monthly Square Enix Manga Volumes Update - September-October 2026 (Digital) (Rillant)", true)]
    [InlineData("Weekly Viz, ShonenJump and MangaPlus Chapter Updates - Weeks 50-52 2026 (Digital) (Rillant)", true)]
    [InlineData("Weekly Manga UP! Chapter Updates - Week 53(a) 2026 (Digital) (Oak)", true)]
    [InlineData("Weekly Viz, ShonenJump and MangaPlus Chapter Updates - Weeks 50-52(a) 2026 (Digital) (Rillant)", true)]
    [InlineData("Manga Million Chapter Update - December 2026 (2026) (Digital) (Rillant)", true)]
    [InlineData("Monthly Emaqi Volumes Update - December 2026 (Digital) (Rillant)", true)]
    public void NyaaGroupedReleasesTest(string input, bool expected)
    {
        var detector = new GroupedReleaseDetector();
        Assert.Equal(expected, detector.IsGroupedRelease(Provider.Nyaa, input));
    }

}
