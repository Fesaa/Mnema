using System;
using System.Globalization;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NetVips;

namespace Mnema.Services.Covers;

/// <summary>
/// Focus lines and halftone dots around a tilted title box
/// </summary>
internal sealed class MangaCoverGenerator : ICoverGenerator
{
    private const int CenterX = CoverCanvas.Width / 2;
    private const int CenterY = 240;
    private const string Ink = "#111111";

    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    private static readonly string[] Colours = ["#ffd21f", "#ff5a4d", "#3ec6ff", "#ff7ab8", "#5fe08a"];

    public Task<Image> CreateCover(string title, CancellationToken cancellationToken = default)
    {
        var random = CoverCanvas.CreateRandom(title);

        using var text = CoverCanvas.DrawTitle(title, CoverFont.DelaGothic, 54, 300, 260, lineSpacing: -6);

        var svg = new StringBuilder($"""<rect width="100%" height="100%" fill="{random.Pick(Colours)}"/>""");
        AppendHalftone(svg);
        AppendFocusLines(svg, random);
        AppendTitleBox(svg, text.Width, text.Height);

        using var background = CoverCanvas.RenderSvg(svg.ToString());

        return Task.FromResult(CoverCanvas.PlaceText(background, text,
            CenterX - text.Width / 2, CenterY - text.Height / 2, Ink));
    }

    /// <summary>
    /// Rows of dots, growing towards the bottom
    /// </summary>
    private static void AppendHalftone(StringBuilder svg)
    {
        const int rowHeight = 9;
        const int dotDistance = 10;

        for (var row = 0; row * rowHeight < CoverCanvas.Height + 20; row++)
        {
            var y = row * rowHeight;
            var radius = (y - 250) / 350d * 5.2;
            if (radius < 0.4) continue;

            for (var x = row % 2 * (dotDistance / 2); x < CoverCanvas.Width + dotDistance; x += dotDistance)
                svg.Append(Invariant, $"""<circle cx="{x}" cy="{y}" r="{radius:0.0}" fill="{Ink}"/>""");
        }
    }

    /// <summary>
    /// Spikes from outside the cover, pointing at the title
    /// </summary>
    private static void AppendFocusLines(StringBuilder svg, Random random)
    {
        const int outside = 560;

        for (double angle = 0; angle < 360; angle += 2 + random.NextDouble() * 5)
        {
            var start = 150 + random.NextDouble() * 80;
            var spread = 0.5 + random.NextDouble() * 1.7;

            svg.Append($"""<path d="M{Point(start, angle)}L{Point(outside, angle - spread)}L{Point(outside, angle + spread)}Z" fill="{Ink}"/>""");
        }
    }

    /// <summary>
    /// A white box with a shadow, both slightly crooked
    /// </summary>
    private static void AppendTitleBox(StringBuilder svg, int textWidth, int textHeight)
    {
        var left = CenterX - textWidth / 2 - 24;
        var top = CenterY - textHeight / 2 - 22;
        var right = left + textWidth + 48;
        var bottom = top + textHeight + 44;

        svg.Append(Invariant, $"""
            <path d="M{left + 6} {top + 14}L{right + 10} {top + 2}L{right + 2} {bottom + 2}L{left + 12} {bottom + 14}Z" fill="{Ink}"/>
            <path d="M{left - 4} {top + 6}L{right + 2} {top - 6}L{right - 6} {bottom - 6}L{left + 4} {bottom + 6}Z" fill="#fff" stroke="{Ink}" stroke-width="5"/>
            """);
    }

    private static string Point(double distance, double angle)
    {
        var radians = angle * Math.PI / 180;
        var x = CenterX + Math.Cos(radians) * distance;
        var y = CenterY + Math.Sin(radians) * distance * 1.15;

        return string.Create(Invariant, $"{x:0.0},{y:0.0}");
    }
}
