using System.Collections.Generic;
using System.Linq;
using Microsoft.Extensions.Localization;

namespace Mnema.Services.Localization;

internal sealed class JsonStringLocalizer(
    IReadOnlyDictionary<string, string> texts,
    IReadOnlyDictionary<string, string> fallback
) : IStringLocalizer
{
    public LocalizedString this[string name] =>
        Find(name) is { } text
            ? new LocalizedString(name, text)
            : new LocalizedString(name, name, resourceNotFound: true);

    public LocalizedString this[string name, params object[] arguments] =>
        Find(name) is { } text
            ? new LocalizedString(name, string.Format(text, arguments))
            : new LocalizedString(name, name, resourceNotFound: true);

    public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures)
    {
        var keys = includeParentCultures ? texts.Keys.Union(fallback.Keys) : texts.Keys;
        return keys.Select(key => this[key]);
    }

    private string? Find(string name)
    {
        if (texts.TryGetValue(name, out var text) && !string.IsNullOrEmpty(text)) return text;

        return fallback.GetValueOrDefault(name);
    }
}
