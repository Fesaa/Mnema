using System;
using System.IO;

namespace Mnema.Services.Covers;

/// <summary>
/// A font bundled in the Assets directory
/// </summary>
internal sealed record CoverFont(string Name, string FileName)
{
    public static readonly CoverFont Spectral = new("Spectral Bold", "Spectral-Bold.ttf");
    public static readonly CoverFont DelaGothic = new("Dela Gothic One", "DelaGothicOne-Regular.ttf");
    public static readonly CoverFont ArchivoBlack = new("Archivo Black", "ArchivoBlack-Regular.ttf");

    public string FilePath { get; } = Path.Combine(AppContext.BaseDirectory, "Assets", FileName);
}
