using System;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NetVips;

namespace Mnema.Services.Covers;

internal sealed class BauhausCoverGenerator : ICoverGenerator
{
    private const int TileSize = 100;
    private const int Columns = CoverCanvas.Width / TileSize;
    private const int Rows = 3;

    private static readonly string[][] Palettes =
    [
        ["#f2e8d5", "#1f3a5f", "#e4572e", "#f3a712", "#a8c5bd"],
        ["#f5efe6", "#2a2d34", "#d1495b", "#edae49", "#00798c"],
        ["#efe9e1", "#3b2c4a", "#f26b5e", "#f7c59f", "#5b8e7d"],
    ];

    /// <summary>
    /// All fill a tile of 100 by 100
    /// </summary>
    private static readonly string[] Shapes =
    [
        // Quarter circle
        """<path d="M0 0H100A100 100 0 0 1 0 100Z"/>""",
        // Circle
        """<circle cx="50" cy="50" r="50"/>""",
        // Triangle
        """<path d="M0 0H100L0 100Z"/>""",
        // Two half circles
        """<path d="M0 0A50 50 0 0 0 100 0ZM0 50A50 50 0 0 0 100 50Z"/>""",
        // Ring
        """<path fill-rule="evenodd" d="M0 50A50 50 0 0 1 100 50A50 50 0 0 1 0 50ZM28 50A22 22 0 0 0 72 50A22 22 0 0 0 28 50Z"/>""",
        // Stripes
        """<path d="M0 0H100V20H0ZM0 40H100V60H0ZM0 80H100V100H0Z"/>""",
    ];

    public Task<Image> CreateCover(string title, CancellationToken cancellationToken = default)
    {
        var random = CoverCanvas.CreateRandom(title);

        using var background = DrawTiles(random, random.Pick(Palettes));
        using var text = CoverCanvas.DrawTitle(title, CoverFont.ArchivoBlack, 46, 344, 236, Enums.Align.Low);

        return Task.FromResult(CoverCanvas.PlaceText(background, text, 28, 332, "#222026"));
    }

    private static Image DrawTiles(Random random, string[] palette)
    {
        var svg = new StringBuilder($"""<rect width="100%" height="100%" fill="{palette[0]}"/>""");

        var previousColour = string.Empty;
        for (var tile = 0; tile < Columns * Rows; tile++)
        {
            var x = tile % Columns * TileSize;
            var y = tile / Columns * TileSize;

            var tileColour = random.Pick(palette.Where(c => c != previousColour).ToList());
            var shapeColour = random.Pick(palette.Where(c => c != tileColour).ToList());
            var rotation = random.Next(4) * 90;
            var shape = random.Pick(Shapes);

            svg.Append($"""
                <g transform="translate({x} {y})">
                  <rect width="{TileSize}" height="{TileSize}" fill="{tileColour}"/>
                  <g fill="{shapeColour}" transform="rotate({rotation} 50 50)">{shape}</g>
                </g>
                """);

            previousColour = tileColour;
        }

        return CoverCanvas.RenderSvg(svg.ToString());
    }
}
