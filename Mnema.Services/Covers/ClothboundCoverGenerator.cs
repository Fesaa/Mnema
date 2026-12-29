using System.Threading;
using System.Threading.Tasks;
using NetVips;

namespace Mnema.Services.Covers;

/// <summary>
/// An old hardcover, linen with a gold frame
/// </summary>
internal sealed class ClothboundCoverGenerator : ICoverGenerator
{

    private const int CenterX = 207;
    private const int CenterY = CoverCanvas.Height / 2 - 10;
    private const int DividerDistance = 39;

    private const string Gold = "#d9b872";

    private static readonly string[] ClothColours = ["#6d1f2a", "#1d3b34", "#1f2c4d", "#4a2a4f", "#2c2a29", "#7a4a1e"];

    public Task<Image> CreateCover(string title, CancellationToken cancellationToken = default)
    {
        var cloth = CoverCanvas.CreateRandom(title).Pick(ClothColours);

        using var text = CoverCanvas.DrawTitle(title, CoverFont.Spectral, 42, 270, 310, lineSpacing: -8);
        var top = CenterY - text.Height / 2;

        using var cover = DrawCover(cloth, top - DividerDistance, top + text.Height + DividerDistance);
        using var background = AddLinenTexture(cover);

        return Task.FromResult(CoverCanvas.PlaceText(background, text, CenterX - text.Width / 2, top, "#e2c480"));
    }

    private static Image DrawCover(string cloth, int topDivider, int bottomDivider) => CoverCanvas.RenderSvg($"""
        <defs>
          <linearGradient id="spine">
            <stop offset="0" stop-opacity=".45"/><stop offset=".05" stop-opacity=".05"/>
            <stop offset=".065" stop-opacity=".4"/><stop offset=".09" stop-opacity="0"/>
          </linearGradient>
          <g id="corner">
            <path d="M34 84V34H84M34 72C58 72 72 58 72 34M34 58C48 58 58 48 58 34"/>
            <circle cx="80" cy="80" r="3" fill="{Gold}"/>
          </g>
          <g id="divider">
            <path d="M0 -9l9 9l-9 9l-9 -9Z" fill="{Gold}" stroke="none"/>
            <path d="M-80 0H-20M20 0H80"/>
          </g>
        </defs>
        <rect width="100%" height="100%" fill="{cloth}"/>
        <rect width="100%" height="100%" fill="url(#spine)"/>
        <g fill="none" stroke="{Gold}" stroke-width="1.5">
          <g transform="translate(14 0) scale(.965 1)">
            <rect x="24" y="24" width="352" height="552" stroke-width="3"/>
            <path d="M84 34H316M84 566H316M34 84V516M366 84V516"/>
            <use href="#corner"/>
            <use href="#corner" transform="translate(400 0) scale(-1 1)"/>
            <use href="#corner" transform="translate(0 600) scale(1 -1)"/>
            <use href="#corner" transform="translate(400 600) scale(-1 -1)"/>
          </g>
          <use href="#divider" transform="translate({CenterX} {topDivider})"/>
          <use href="#divider" transform="translate({CenterX} {bottomDivider})"/>
        </g>
        """);


    private static Image AddLinenTexture(Image cover)
    {
        const int stretch = 4;
        const int strength = 11;

        using var warpNoise = Image.Gaussnoise(CoverCanvas.Width, CoverCanvas.Height / stretch, sigma: strength, mean: 0, seed: 1);
        using var weftNoise = Image.Gaussnoise(CoverCanvas.Width / stretch, CoverCanvas.Height, sigma: strength, mean: 0, seed: 2);
        using var warp = warpNoise.Resize(1, vscale: stretch);
        using var weft = weftNoise.Resize(stretch, vscale: 1);

        using var withWarp = cover + warp;
        using var withWeft = withWarp + weft;
        using var linen = withWeft.Cast(Enums.BandFormat.Uchar);

        return linen.Copy(interpretation: Enums.Interpretation.Srgb);
    }
}
