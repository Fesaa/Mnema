using System.Collections.Generic;
using Mnema.Integrations.Kavita;

namespace Mnema.Tests.Integrations;

public class KavitaPathMapperTests
{
    private static readonly List<KavitaPathMapping> Mappings =
    [
        new() { Kavita = "/manga", Mnema = "/data/library/manga" },
        new() { Kavita = "/manga/special", Mnema = "/data/special" },
    ];

    [Theory]
    [InlineData("/manga/series", "/data/library/manga/series")]
    [InlineData("/manga/series/", "/data/library/manga/series")]
    [InlineData("/manga", "/data/library/manga")]
    [InlineData("/manga/special/series", "/data/special/series")]
    [InlineData("/mangaka/series", "/mangaka/series")]
    [InlineData("/elsewhere/series", "/elsewhere/series")]
    [InlineData("\\manga\\series", "/data/library/manga/series")]
    public void ToMnema(string kavitaPath, string expected)
        => Assert.Equal(expected, KavitaPathMapper.ToMnema(kavitaPath, Mappings));

    [Theory]
    [InlineData("/data/library/manga/series", "/manga/series")]
    [InlineData("/data/special/series", "/manga/special/series")]
    [InlineData("/data/library/mangaka", "/data/library/mangaka")]
    [InlineData("/elsewhere/series", "/elsewhere/series")]
    public void ToKavita(string mnemaPath, string expected)
        => Assert.Equal(expected, KavitaPathMapper.ToKavita(mnemaPath, Mappings));

    [Fact]
    public void IncompleteMappingsAreIgnored()
    {
        List<KavitaPathMapping> mappings =
        [
            new() { Kavita = "", Mnema = "/data" },
            new() { Kavita = "/manga", Mnema = " " },
        ];

        Assert.Equal("/manga/series", KavitaPathMapper.ToMnema("/manga/series", mappings));
        Assert.Equal("/data/series", KavitaPathMapper.ToKavita("/data/series", mappings));
    }

    [Fact]
    public void NoMappings_KeepsThePath()
    {
        Assert.Equal("/manga/series", KavitaPathMapper.ToMnema("/manga/series", []));
        Assert.Equal("/manga/series", KavitaPathMapper.ToKavita("/manga/series", []));
    }
}
