using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Mnema.Common.Helpers;

/// <summary>
/// Platform independent helpers for the "user paths" Mnema stores and receives.
/// User paths always use <c>/</c>, are relative to the configured BaseDir and, when BaseDir is empty, are
/// absolute (<c>/data/manga</c> on unix, <c>C:/Manga</c> on Windows) so every drive is reachable.
/// </summary>
public static partial class PathHelper
{
    private static readonly string[] ReservedWindowsNames =
    [
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    ];

    [GeneratedRegex(@"^[A-Za-z]:")]
    private static partial Regex DrivePrefix();

    /// <summary>
    /// True when no BaseDir is configured, meaning the whole file system (all drives on Windows) is the root
    /// </summary>
    public static bool IsRootMode(string? baseDir) => string.IsNullOrWhiteSpace(baseDir);

    /// <summary>
    /// Paths are compared case-insensitively on Windows only
    /// </summary>
    public static StringComparison PlatformComparison => OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    /// <summary>
    /// Converts every separator to <c>/</c>
    /// </summary>
    public static string Normalize(string? path) => (path ?? string.Empty).Replace('\\', '/');

    /// <summary>
    /// Are two paths equal to each other
    /// </summary>
    /// <param name="path"></param>
    /// <param name="other"></param>
    /// <returns></returns>
    public static bool PathEquals(this string? path, string? other) => string.Equals(Normalize(path).Normalize(), Normalize(other).Normalize(), PlatformComparison);

    /// <summary>
    /// A user path segment must never navigate (<c>..</c>), checked per segment so names like "Vol..1" stay valid
    /// </summary>
    public static bool ContainsTraversal(string? path)
        => Normalize(path).Split('/').Any(segment => segment.Trim() == "..");

    /// <summary>
    /// Makes a single file/directory name safe to create. Only does something on Windows, existing unix
    /// libraries keep the names they have.
    /// </summary>
    public static string SanitizeSegment(string name, bool forceWindows = false)
    {
        if (!forceWindows && !OperatingSystem.IsWindows()) return name;

        var sb = new StringBuilder(name.Length);
        foreach (var c in name)
        {
            sb.Append(c is < ' ' or '<' or '>' or ':' or '"' or '/' or '\\' or '|' or '?' or '*' ? '_' : c);
        }

        // Windows silently strips trailing dots and spaces, which makes the directory unreachable by its name
        var result = sb.ToString().TrimEnd('.', ' ');
        if (result.Length == 0) return "_";

        var stem = result.Split('.')[0].TrimEnd(' ');
        if (ReservedWindowsNames.Contains(stem, StringComparer.OrdinalIgnoreCase))
            result = "_" + result;

        return result;
    }

    /// <summary>
    /// Resolves a user path to a path on disk
    /// </summary>
    /// <exception cref="ArgumentException">If the path escaped the BaseDir</exception>
    public static string Combine(string? baseDir, string? userPath, bool forceWindows = false)
    {
        if (ContainsTraversal(userPath))
            throw new ArgumentException("Paths must not contain ..", nameof(userPath));

        var windows = forceWindows || OperatingSystem.IsWindows();
        var relative = Normalize(userPath).TrimStart('/');

        if (!IsRootMode(baseDir))
        {
            if (DrivePrefix().IsMatch(relative))
                throw new ArgumentException("Paths must be relative to the base directory", nameof(userPath));

            return string.IsNullOrEmpty(relative) ? baseDir! : Path.Join(baseDir, relative);
        }

        if (!windows)
            return "/" + relative;

        if (DrivePrefix().IsMatch(relative))
        {
            // "C:" alone is drive-relative on Windows (current directory of that drive), always anchor it
            var rest = relative[2..].TrimStart('/');
            return relative[..2] + "\\" + rest.Replace('/', '\\');
        }

        // No drive given, that is the root of the current drive
        return "\\" + relative.Replace('/', '\\');
    }

    /// <summary>
    /// Converts a path on disk back to a user path, always using <c>/</c>
    /// </summary>
    public static string ToRelative(string fullPath, string? baseDir, bool forceWindows = false)
    {
        var path = Normalize(fullPath);
        if (IsRootMode(baseDir)) return path;

        var prefix = Normalize(baseDir).TrimEnd('/');

        if (prefix.Length == 0 || !IsUnder(path, prefix, forceWindows))
            return path;

        return path[prefix.Length..];
    }

    /// <summary>
    /// Splits a user path in the directory containing the last segment, and that segment
    /// </summary>
    /// <example><c>book/author/series</c> => (<c>book/author</c>, <c>series</c>)</example>
    public static (string Parent, string Name) SplitLastSegment(string? userPath)
    {
        var path = Normalize(userPath).TrimEnd('/');
        var idx = path.LastIndexOf('/');

        return idx < 0 ? (string.Empty, path) : (path[..idx], path[(idx + 1)..]);
    }

    /// <summary>
    /// True if <paramref name="path"/> is <paramref name="directory"/> or below it, ignoring separator style
    /// </summary>
    public static bool IsUnder(string path, string directory, bool forceWindows = false)
    {
        var p = Normalize(path).TrimEnd('/');
        var d = Normalize(directory).TrimEnd('/');
        var comparison = forceWindows ? StringComparison.OrdinalIgnoreCase : PlatformComparison;

        if (d.Length == 0) return true;
        if (!p.StartsWith(d, comparison)) return false;

        return p.Length == d.Length || p[d.Length] == '/';
    }
}
