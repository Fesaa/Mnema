using System;
using Mnema.API.Monitoring;
using Mnema.Common;
using Mnema.Common.Exceptions;
using Mnema.Models.DTOs.Content;
using Mnema.Models.Entities.Content;
using Mnema.Models.Enums;
using Xunit;

namespace Mnema.Tests.Models;

public class SeriesDirectoryTests
{
    private static DownloadRequestDto Request(string baseDir, string? overwrite)
    {
        var metadata = new MetadataBag();
        metadata.SetKey(RequestConstants.DirectoryOverwrite, overwrite);

        return new DownloadRequestDto
        {
            Provider = Provider.Nyaa,
            Id = "id",
            BaseDir = baseDir,
            TempTitle = "temp",
            Metadata = metadata,
        };
    }

    [Fact]
    public void SeriesDirectory_WithoutOverwrite_UsesTitle()
    {
        Assert.Equal("book/author/My Series", Request("book/author", null).SeriesDirectory("My Series"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void SeriesDirectory_BlankOverwrite_UsesTitle(string overwrite)
    {
        Assert.Equal("book/My Series", Request("book", overwrite).SeriesDirectory("My Series"));
    }

    [Fact]
    public void SeriesDirectory_WithOverwrite_ReplacesTitleOnly()
    {
        var dir = Request("book/author", "series_other_title").SeriesDirectory("My Series");

        Assert.Equal("book/author/series_other_title", dir);
    }

    [Fact]
    public void SeriesDirectoryName_TrimsOverwrite()
    {
        Assert.Equal("other", Request("book", "  other ").SeriesDirectoryName("My Series"));
    }

    [Theory]
    [InlineData("series_other_title")]
    [InlineData("Vol..1")]
    [InlineData("")]
    [InlineData(null)]
    public void Validate_Valid(string? overwrite)
    {
        var metadata = new MetadataBag();
        metadata.SetValue(RequestConstants.DirectoryOverwrite.Key, overwrite ?? "");

        metadata.Validate(RequestConstants.DirectoryOverwrite);
    }

    [Fact]
    public void Validate_Absent_IsValid()
    {
        new MetadataBag().Validate(RequestConstants.DirectoryOverwrite);
    }

    [Theory]
    [InlineData("author/series")]
    [InlineData("author\\series")]
    [InlineData("/series")]
    [InlineData("..")]
    [InlineData(" . ")]
    public void Validate_Invalid(string overwrite)
    {
        var metadata = new MetadataBag();
        metadata.SetValue(RequestConstants.DirectoryOverwrite.Key, overwrite);

        Assert.Throws<BadRequestException>(() => metadata.Validate(RequestConstants.DirectoryOverwrite));
    }

    [Fact]
    public void Validate_ReportsAllErrors()
    {
        var metadata = new MetadataBag();
        metadata.SetValue(RequestConstants.DirectoryOverwrite.Key, "a/b");
        metadata.SetValue("other", "..");

        var other = MetadataKeys.DirectoryName("other");

        var ex = Assert.Throws<BadRequestException>(() => metadata.Validate(RequestConstants.DirectoryOverwrite, other));
        Assert.Equal(2, ex.Message.Split(System.Environment.NewLine).Length);
    }

    [Fact]
    public void Set_Invalid_Throws()
    {
        Assert.Throws<ArgumentException>(() => new MetadataBag().SetKey(RequestConstants.DirectoryOverwrite, "a/b"));
    }

    [Fact]
    public void Set_Blank_RemovesKey()
    {
        var metadata = new MetadataBag();
        metadata.SetKey(RequestConstants.DirectoryOverwrite, "name");
        metadata.SetKey(RequestConstants.DirectoryOverwrite, " ");

        Assert.False(metadata.HasKey(RequestConstants.DirectoryOverwrite));
    }

    [Fact]
    public void MonitoredSeries_DirectoryName()
    {
        var series = new MonitoredSeries
        {
            Title = "t", BaseDir = "book", Metadata = new MetadataBag(),
            TitleOverride = "", MangaBakaId = "", HardcoverId = "", ExternalId = "",
        };

        Assert.Equal("My Series", series.DirectoryName("My Series"));

        series.Metadata.SetKey(RequestConstants.DirectoryOverwrite, "other");
        Assert.Equal("other", series.DirectoryName("My Series"));
    }

    [Fact]
    public void MetadataForDownloadRequest_DoesNotChangeTheSeries()
    {
        var series = new MonitoredSeries
        {
            Id = System.Guid.NewGuid(), Title = "t", BaseDir = "book", Metadata = new MetadataBag(),
            TitleOverride = "Override", MangaBakaId = "42", HardcoverId = "", ExternalId = "1529",
        };
        series.Metadata.SetKey(RequestConstants.ScanlationGroupKey, "group");

        var metadata = series.MetadataForDownloadRequest();
        metadata.SetKey(RequestConstants.FirstDownload, true);
        metadata[RequestConstants.ScanlationGroupKey.Key].Add("another");

        Assert.Equal("Override", metadata.GetKey(RequestConstants.TitleOverride));
        Assert.Equal("1529", metadata.GetKey(RequestConstants.ExternalIdKey));
        Assert.True(metadata.GetKey(RequestConstants.IgnoreNonMatchedVolumes));

        Assert.Equal(["group"], Assert.Single(series.Metadata).Value);
    }
}
