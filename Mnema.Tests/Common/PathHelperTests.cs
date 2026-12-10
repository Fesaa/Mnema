using System;
using Mnema.Common.Helpers;

namespace Mnema.Tests.Common;

public class PathHelperTests
{
    [Theory]
    [InlineData("a/../b", true)]
    [InlineData("a\\..\\b", true)]
    [InlineData("..", true)]
    [InlineData("Vol..1/x", false)]
    [InlineData("", false)]
    public void ContainsTraversal_ChecksSegments(string path, bool expected)
        => Assert.Equal(expected, PathHelper.ContainsTraversal(path));

    [Theory]
    [InlineData("Re:Zero", "Re_Zero")]
    [InlineData("What?", "What_")]
    [InlineData("Trailing. ", "Trailing")]
    [InlineData("CON", "_CON")]
    [InlineData("a<b>c|d*e\"f", "a_b_c_d_e_f")]
    [InlineData("...", "_")]
    public void SanitizeSegment_Windows(string input, string expected)
        => Assert.Equal(expected, PathHelper.SanitizeSegment(input, forceWindows: true));

    [Fact]
    public void Combine_RootMode_Windows_AnchorsDrives()
    {
        Assert.Equal("C:\\Manga\\x", PathHelper.Combine("", "C:/Manga/x", forceWindows: true));
        Assert.Equal("D:\\", PathHelper.Combine("", "/D:", forceWindows: true));
        Assert.Equal("D:\\a", PathHelper.Combine("", "D:\\a", forceWindows: true));
    }

    [Fact]
    public void Combine_RootMode_Unix_IsAbsolute()
        => Assert.Equal("/data/x", PathHelper.Combine("", "data/x", forceWindows: false));

    [Fact]
    public void Combine_WithBase_RejectsDrivesAndTraversal()
    {
        Assert.Throws<ArgumentException>(() => PathHelper.Combine("/base", "C:/x"));
        Assert.Throws<ArgumentException>(() => PathHelper.Combine("/base", "../x"));
    }

    [Fact]
    public void ToRelative_IgnoresSeparatorStyleAndCase()
    {
        Assert.Equal("/Series/a.cbz", PathHelper.ToRelative("C:\\Lib\\Series\\a.cbz", "C:/Lib", forceWindows: true));
        Assert.Equal("/Series/a.cbz", PathHelper.ToRelative("c:\\lib\\Series\\a.cbz", "C:\\Lib", forceWindows: true));
        Assert.Equal("C:/x/a.cbz", PathHelper.ToRelative("C:\\x\\a.cbz", ""));
    }

    [Fact]
    public void ToRelative_DoesNotStripPrefixOfSiblingDirectory()
    {
        Assert.Equal("/data2/manga/x", PathHelper.ToRelative("/data2/manga/x", "/data"));
        Assert.Equal("/data2/manga/x", PathHelper.ToRelative("/data2/manga/x", "/data/"));
    }

    [Theory]
    [InlineData("/data")]
    [InlineData("/data/")]
    public void ToRelative_ResultIsIndependentOfTrailingSlashOnBaseDir(string baseDir)
        => Assert.Equal("/manga/x", PathHelper.ToRelative("/data/manga/x", baseDir));

    [Fact]
    public void ToRelative_BaseDirItselfIsEmpty()
        => Assert.Equal(string.Empty, PathHelper.ToRelative("/data", "/data/"));

    [Fact]
    public void IsUnder_RequiresSegmentBoundary()
    {
        Assert.True(PathHelper.IsUnder("C:\\dl\\x", "C:/dl", forceWindows: true));
        Assert.False(PathHelper.IsUnder("C:/dl-other/x", "C:/dl", forceWindows: true));
    }

    [Theory]
    [InlineData("book/author/series", "book/author", "series")]
    [InlineData("/media/manga/series", "/media/manga", "series")]
    [InlineData("series", "", "series")]
    [InlineData("/series", "", "series")]
    [InlineData("book\\series", "book", "series")]
    [InlineData("book/series/", "book", "series")]
    [InlineData("", "", "")]
    public void SplitLastSegment_SplitsParentAndName(string path, string parent, string name)
        => Assert.Equal((parent, name), PathHelper.SplitLastSegment(path));
}
