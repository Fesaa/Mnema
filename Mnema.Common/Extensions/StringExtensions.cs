using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using Mnema.Common.Exceptions;
using Mnema.Common.Helpers;

namespace Mnema.Common.Extensions;

public static class StringExtensions
{
    private const RegexOptions MatchOptions =
        RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant;

    private const string EmptyString = "<empty string>";

    private static readonly TimeSpan RegexTimeout = TimeSpan.FromMilliseconds(500);

    private static readonly Regex NormalizeRegex = new(@"[^\p{L}0-9\+!＊！＋]",
        MatchOptions, RegexTimeout);

    extension(string? s)
    {
        public string ToNormalized()
        {
            return string.IsNullOrEmpty(s) ? string.Empty : NormalizeRegex.Replace(s, string.Empty).Trim().ToLower();
        }

        public string CleanForLogging()
        {
            return string.IsNullOrEmpty(s) ? string.Empty : s.Replace("\n", string.Empty).Replace("\r", string.Empty);
        }

        public string OrNonEmpty(params string?[] other)
        {
            if (!string.IsNullOrEmpty(s)) return s;

            foreach (var s1 in other)
                if (!string.IsNullOrEmpty(s1))
                    return s1;

            return string.Empty;
        }

        public string PadFloat(int totalWidth, char paddingChar)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(totalWidth);
            if (string.IsNullOrEmpty(s)) return string.Empty;

            var parts = s.Split(".");
            if (parts.Length < 2) return s.PadLeft(totalWidth, paddingChar);

            return parts[0].PadLeft(totalWidth, paddingChar) + "." + parts[1];
        }

        public string Limit(int n)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;

            if (s.Length < n || n < 3) return s;

            return s[(n - 3)..] + "...";
        }

        public string I()
        {
            return string.IsNullOrEmpty(s) ? EmptyString : s;
        }

        public float AsFloat(float defaultValue = 0.0f)
        {
            return string.IsNullOrEmpty(s) ? defaultValue : float.Parse(s, CultureInfo.InvariantCulture);
        }

        public string NormalizeVolumeMarker()
        {
            if (string.IsNullOrWhiteSpace(s)) return string.Empty;

            return float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
                ? value.ToString(CultureInfo.InvariantCulture)
                : s.Trim().ToLowerInvariant();
        }

        public string GetUrlExtension(string? fallback = null)
        {
            if (string.IsNullOrWhiteSpace(s)) return string.Empty;

            var path = s.Split(['?', '#'], StringSplitOptions.RemoveEmptyEntries)[0];
            var ext = Path.GetExtension(path);
            return string.IsNullOrEmpty(ext) ? fallback ?? ".jpeg" : ext;
        }
    }

    extension(string s)
    {
        public string RemovePrefix(string other, StringComparison comparison = StringComparison.CurrentCulture)
        {
            if (string.IsNullOrEmpty(other) || s.Length < other.Length) return s;

            if (!s.StartsWith(other, comparison)) return s;

            return s[other.Length..];
        }

        public string RemoveSuffix(string other, StringComparison comparison = StringComparison.CurrentCulture)
        {
            if (string.IsNullOrEmpty(other) || s.Length < other.Length) return s;

            if (!s.EndsWith(other, comparison)) return s;

            return s[..^other.Length];
        }

        public int AsInt()
        {
            return int.TryParse(s, out var result) ? result : 0;
        }

        public DateTime? AsDateTime(string format)
        {
            return DateTime.TryParseExact(s.Trim(), format, CultureInfo.InvariantCulture, DateTimeStyles.None,
                out var result)
                ? result.ToUniversalTime()
                : null;
        }

        public string GetFileType()
        {
            return Path.GetExtension(s.Split('?').First());
        }

        public string ToCamelCase()
        {
            return JsonNamingPolicy.CamelCase.ConvertName(s);
        }

        public List<string> SplitNonEmpty(string separator)
        {
            return s.Split(separator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        }

        public List<string> SplitNonEmpty(char separator)
        {
            return s.Split(separator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        }

        public void EnsureValidUserFilePath()
        {
            if (PathHelper.ContainsTraversal(s))
                throw new MnemaException("File paths must not contain ..");
        }
    }

    private static readonly string[] SizeSuffixes = {
        "B", "KB", "MB", "GB", "TB", "PB", "EB", "ZB", "YB" };

    public static string AsHumanReadableSize(this long size)
    {
        Debug.Assert(SizeSuffixes.Length > 0);

        const string formatTemplate = "{0}{1:0.#} {2}";

        if (size == 0)
        {
            return string.Format(formatTemplate, null, 0, SizeSuffixes[0]);
        }

        var absSize = Math.Abs((double)size);
        var fpPower = Math.Log(absSize, 1000);
        var intPower = (int)fpPower;
        var iUnit = intPower >= SizeSuffixes.Length
            ? SizeSuffixes.Length - 1
            : intPower;
        var normSize = absSize / Math.Pow(1000, iUnit);

        return string.Format(
            formatTemplate,
            size < 0 ? "-" : null, normSize, SizeSuffixes[iUnit]);
    }
}
