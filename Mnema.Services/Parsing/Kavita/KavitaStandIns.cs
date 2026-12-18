// Stand-ins for the Kavita types the vendored Parser.cs uses, so it can be copied over from upstream without edits.
// They mirror Kavita's own definitions (same namespaces, names and values); only what Parser.cs touches is included.
// If a sync fails to compile, add the missing member here rather than editing Parser.cs.

using System;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;

namespace Kavita.Models.Constants
{
    public static class ParserConstants
    {
        public const string DefaultChapter = "-100000";
        public const string LooseLeafVolume = "-100000";
        public const int DefaultChapterNumber = -100_000;
        public const int LooseLeafVolumeNumber = -100_000;
        public const int SpecialVolumeNumber = 100_000;
        public const string SpecialVolume = "100000";
    }
}

namespace Kavita.Models.Entities.Enums
{
    public enum LibraryType
    {
        Manga = 0,
        Comic = 1,
        Book = 2,
        Image = 3,
        LightNovel = 4,
        ComicVine = 5,
    }

    public enum MangaFormat
    {
        Image = 0,
        Archive = 1,
        Unknown = 2,
        Epub = 3,
        Pdf = 4,
    }
}

namespace Kavita.Models.Entities.Enums.Font
{
    public enum FontProvider
    {
        System = 1,
        User = 2,
    }
}

namespace Kavita.Models.Entities
{
    using Kavita.Models.Entities.Enums.Font;

    /// <summary>Only used by <c>Parser.ParseEpubFontFromFilename</c>, which Mnema doesn't call</summary>
    public class EpubFont
    {
        public required string Family { get; set; }
        public required string Name { get; set; }
        public required string NormalizedName { get; set; }
        public required string FileName { get; set; }
        public FontProvider Provider { get; set; }
        public required string Style { get; set; }
        public required string Weight { get; set; }
    }
}

namespace Kavita.Common.Extensions
{
    /// <summary>Copies of the Kavita string extensions Parser.cs calls</summary>
    internal static class KavitaStringExtensions
    {
        private static readonly Regex RepeatedSlashRegex = new("/{2,}",
            RegexOptions.Compiled, TimeSpan.FromMilliseconds(500));

        private static readonly Regex NormalizeRegex = new(@"[^\p{L}0-9\+!＊！＋]",
            RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(500));

        extension(string? value)
        {
            public string ToNormalized()
            {
                return string.IsNullOrEmpty(value) ? string.Empty : NormalizeRegex.Replace(value, string.Empty).Trim().ToLower();
            }

            public string NormalizePath()
            {
                if (string.IsNullOrEmpty(value)) return string.Empty;

                var path = OperatingSystem.IsWindows() ? value.Replace('\\', Path.AltDirectorySeparatorChar) : value;
                if (!path.Contains("//", StringComparison.Ordinal)) return path;

                var isUnc = OperatingSystem.IsWindows() && path.StartsWith("//", StringComparison.Ordinal);
                var collapsed = RepeatedSlashRegex.Replace(path, "/");
                return isUnc ? "/" + collapsed : collapsed;
            }

            public float AsFloat(float defaultValue = 0.0f)
            {
                return string.IsNullOrEmpty(value) ? defaultValue : float.Parse(value, CultureInfo.InvariantCulture);
            }
        }
    }
}
