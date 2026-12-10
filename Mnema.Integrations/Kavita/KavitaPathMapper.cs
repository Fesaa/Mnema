using System;
using System.Collections.Generic;
using System.Linq;
using Mnema.Common.Helpers;

namespace Mnema.Integrations.Kavita;

/// <summary>
/// Translates paths between how Kavita and Mnema see the same files, using the <see cref="KavitaPathMapping"/>s
/// of the integration. Mnema paths are full paths on disk (including the base directory).
/// </summary>
public static class KavitaPathMapper
{
    /// <summary>
    /// A path in Kavita to the path in Mnema. The most specific mapping wins, without one the path is the same
    /// </summary>
    public static string ToMnema(string kavitaPath, IEnumerable<KavitaPathMapping> mappings)
        => Map(kavitaPath, mappings.Select(m => (From: m.Kavita, To: m.Mnema)));

    /// <summary>
    /// A path in Mnema to the path in Kavita. The most specific mapping wins, without one the path is the same
    /// </summary>
    public static string ToKavita(string mnemaPath, IEnumerable<KavitaPathMapping> mappings)
        => Map(mnemaPath, mappings.Select(m => (From: m.Mnema, To: m.Kavita)));

    private static string Map(string path, IEnumerable<(string From, string To)> mappings)
    {
        var normalized = PathHelper.Normalize(path).TrimEnd('/');

        var mapping = mappings
            .Where(m => !string.IsNullOrWhiteSpace(m.From) && !string.IsNullOrWhiteSpace(m.To))
            .Select(m => (From: PathHelper.Normalize(m.From).TrimEnd('/'), To: PathHelper.Normalize(m.To).TrimEnd('/')))
            .Where(m => PathHelper.IsUnder(normalized, m.From))
            .OrderByDescending(m => m.From.Length)
            .Cast<(string From, string To)?>()
            .FirstOrDefault();

        if (mapping == null) return normalized;

        return mapping.Value.To + normalized[mapping.Value.From.Length..];
    }
}
