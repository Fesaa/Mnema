using System;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NetVips;

namespace Mnema.Services.Covers;

/// <summary>
/// The title on paper, with a huge cropped first letter
/// </summary>
internal sealed class EditorialCoverGenerator : ICoverGenerator
{
    private sealed record Palette(string Paper, string Ink, string Accent);

    private static readonly Palette[] Palettes =
    [
        new("#f3ede1", "#1e1c1a", "#d64933"),
        new("#e9ece6", "#182624", "#2f7d6d"),
        new("#f2e6e2", "#2c1820", "#b03a5c"),
        new("#e8eaf0", "#161c30", "#3e58b4"),
        new("#f4ead0", "#281e10", "#d6921e"),
    ];

    public Task<Image> CreateCover(string title, CancellationToken cancellationToken = default)
    {
        var palette = CoverCanvas.CreateRandom(title).Pick(Palettes);

        using var background = CoverCanvas.RenderSvg($"""
            <rect width="100%" height="100%" fill="{palette.Paper}"/>
            <rect x="32" y="30" width="48" height="5" fill="{palette.Ink}"/>
            """);
        using var withInitial = PlaceInitial(background, title, palette.Accent);
        using var text = CoverCanvas.DrawTitle(title, CoverFont.Spectral, 50, 336, 270, Enums.Align.Low, lineSpacing: -14);

        return Task.FromResult(CoverCanvas.PlaceText(withInitial, text, 32, 52, palette.Ink));
    }

    private static Image PlaceInitial(Image background, string title, string colour)
    {
        var letter = title.EnumerateRunes().FirstOrDefault(Rune.IsLetterOrDigit, title.EnumerateRunes().First());
        var size = CoverCanvas.IsCjk(letter) ? 360 : 520;

        using var initial = CoverCanvas.DrawText(Rune.ToUpperInvariant(letter).ToString(), CoverFont.Spectral, size);

        var x = CoverCanvas.Width + 20 - initial.Width;
        var y = Math.Max(CoverCanvas.Height + 12 - initial.Height, 190);

        return CoverCanvas.PlaceText(background, initial, x, y, colour);
    }
}
