using System;
using System.Globalization;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NetVips;

namespace Mnema.Services.Covers;

/// <summary>
/// Layered hills with a sun or moon behind them
/// </summary>
internal sealed class LandscapeCoverGenerator : ICoverGenerator
{
    private const int StarCount = 45;

    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    /// <param name="Sky">From top to bottom</param>
    /// <param name="Sun"></param>
    /// <param name="Hills">From far to near</param>
    private sealed record Palette(string[] Sky, string Sun, string[] Hills);

    private static readonly Palette[] Palettes =
    [
        new(["#2b2350", "#a4507d", "#f59f7c"], "#ffe3b0", ["#8a4574", "#5f3465", "#3b2550", "#1f1636"]),
        new(["#0d1b3a", "#23457a", "#6e9cc0"], "#f4f1de", ["#456f9b", "#2d507c", "#1b355c", "#0c1c37"]),
        new(["#12403f", "#3f8a7a", "#e3d59a"], "#fff4c9", ["#4f9180", "#2f6d63", "#1b4c49", "#0c2e30"]),
        new(["#4a1c2c", "#b8443c", "#f6b25e"], "#fff0c2", ["#a8453f", "#7a2c38", "#501d30", "#2c1020"]),
        new(["#1c1b3f", "#5b4b9a", "#d9a5d6"], "#fdeaf5", ["#7b64ad", "#54458a", "#352c64", "#1b163b"]),
        new(["#17323f", "#3d7c94", "#f3c9a2"], "#fff3df", ["#5a8c99", "#386777", "#214656", "#102833"]),
        new(["#33241d", "#95613a", "#efc981"], "#fff5d6", ["#99693f", "#6f472e", "#4a2e22", "#281812"]),
    ];

    public Task<Image> CreateCover(string title, CancellationToken cancellationToken = default)
    {
        var random = CoverCanvas.CreateRandom(title);
        var palette = random.Pick(Palettes);

        var svg = new StringBuilder();
        AppendSky(svg, palette.Sky);
        AppendStars(svg, random);
        AppendSun(svg, random, palette.Sun);

        for (var layer = 0; layer < palette.Hills.Length; layer++)
            AppendHills(svg, random, layer, palette.Hills[layer]);

        using var background = CoverCanvas.RenderSvg(svg.ToString());
        using var text = CoverCanvas.DrawTitle(title, CoverFont.Spectral, 46, 330, 235, lineSpacing: -12);

        return Task.FromResult(CoverCanvas.PlaceText(background, text,
            (CoverCanvas.Width - text.Width) / 2, 44, "#fffaf0"));
    }

    private static void AppendSky(StringBuilder svg, string[] colours)
    {
        svg.Append($"""
            <defs><linearGradient id="sky" x1="0" y1="0" x2="0" y2="1">
              <stop offset="0" stop-color="{colours[0]}"/>
              <stop offset=".4" stop-color="{colours[1]}"/>
              <stop offset=".72" stop-color="{colours[2]}"/>
            </linearGradient></defs>
            <rect width="100%" height="100%" fill="url(#sky)"/>
            """);
    }

    private static void AppendStars(StringBuilder svg, Random random)
    {
        for (var i = 0; i < StarCount; i++)
        {
            var x = random.Next(CoverCanvas.Width);
            var y = random.Next(230);
            var radius = 0.5 + random.NextDouble();

            svg.Append(Invariant, $"""<circle cx="{x}" cy="{y}" r="{radius:0.0}" fill="#fff" opacity=".55"/>""");
        }
    }

    private static void AppendSun(StringBuilder svg, Random random, string colour)
    {
        var x = random.Next(90, 310);

        svg.Append($"""
            <circle cx="{x}" cy="375" r="78" fill="{colour}" opacity=".18"/>
            <circle cx="{x}" cy="375" r="56" fill="{colour}"/>
            """);
    }

    private static void AppendHills(StringBuilder svg, Random random, int layer, string colour)
    {
        var wideOffset = random.NextDouble() * 6;
        var narrowOffset = random.NextDouble() * 6;

        svg.Append($"""<path fill="{colour}" d="M0 {CoverCanvas.Height}""");

        for (var x = 0; x <= CoverCanvas.Width; x += 4)
        {
            var wideWave = Math.Sin(x / (62d - layer * 4) + wideOffset) * 24;
            var narrowWave = Math.Sin(x / 27d + narrowOffset) * 9;
            var y = 400 + layer * 48 + wideWave + narrowWave;

            // The far hills get peaks
            if (layer < 2) y -= Math.Abs((x / 46d + wideOffset) % 2 - 1) * 26;

            svg.Append(Invariant, $"L{x} {y:0.0}");
        }

        svg.Append($"""L{CoverCanvas.Width} {CoverCanvas.Height}Z"/>""");
    }
}
