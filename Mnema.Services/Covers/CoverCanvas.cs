using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using NetVips;

namespace Mnema.Services.Covers;

/// <summary>
/// The drawing tools shared by all <see cref="ICoverGenerator"/>s. Colours are always #rrggbb
/// </summary>
internal static class CoverCanvas
{
    public const int Width = 400;
    public const int Height = 600;

    private const int MinWordWrapSize = 24;
    private const int MinTitleSize = 12;

    private const int Dpi = 72;

    public static Random CreateRandom(string title)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(title));

        return new Random(BinaryPrimitives.ReadInt32LittleEndian(hash));
    }

    public static T Pick<T>(this Random random, IReadOnlyList<T> options) => options[random.Next(options.Count)];

    public static bool IsCjk(Rune rune) => rune.Value >= 0x2E80;

    public static Image RenderSvg(string content)
    {
        var svg = $"""<svg xmlns="http://www.w3.org/2000/svg" width="{Width}" height="{Height}">{content}</svg>""";

        using var image = Image.SvgloadBuffer(Encoding.UTF8.GetBytes(svg));
        using var flattened = image.Flatten();

        return flattened.CopyMemory();
    }

    public static Image DrawText(string text, CoverFont font, int size) =>
        Image.Text(WebUtility.HtmlEncode(text), font: $"{font.Name} {size}", fontfile: font.FilePath, dpi: Dpi);

    public static Image DrawTitle(string title, CoverFont font, int maxSize, int maxWidth, int maxHeight,
        Enums.Align align = Enums.Align.Centre, int lineSpacing = 0)
    {
        var markup = WebUtility.HtmlEncode(title);

        if (title.EnumerateRunes().Any(IsCjk))
            lineSpacing = 8;

        for (var size = maxSize; ; size -= 2)
        {
            // Very long words are only broken up once the text would get too small
            var wrap = size > MinWordWrapSize ? Enums.TextWrap.Word : Enums.TextWrap.WordChar;
            var text = Image.Text(markup, font: $"{font.Name} {size}", fontfile: font.FilePath, width: maxWidth,
                align: align, wrap: wrap, dpi: Dpi, spacing: lineSpacing);

            if (text.Width <= maxWidth && text.Height <= maxHeight) return text;

            using (text)
            {
                if (size <= MinTitleSize)
                {
                    return text.ThumbnailImage(maxWidth, height: maxHeight, size: Enums.Size.Down);
                }
            }
        }
    }

    public static Image PlaceText(Image background, Image text, int x, int y, string colour)
    {
        using var mask = text.Embed(x, y, Width, Height);
        using var result = mask.Ifthenelse(ParseColour(colour), background, blend: true);

        return result.CopyMemory();
    }

    private static double[] ParseColour(string colour) =>
        Convert.FromHexString(colour.AsSpan(1)).Select(channel => (double)channel).ToArray();
}
