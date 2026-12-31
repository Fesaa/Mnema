using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Extensions.Localization;
using Mnema.Common.Localization;

namespace Mnema.Common.Exceptions;

public abstract class LocalizedException(IReadOnlyList<LocalizedText> texts, Exception? innerException = null)
    : Exception(Join(texts.Select(t => t.ToDefaultLanguage())), innerException)
{
    protected LocalizedException(Exception? innerException, string key, params object?[] arguments)
        : this([new LocalizedText(key, arguments)], innerException) {}

    public string Localize(IStringLocalizer localizer)
    {
        return Join(texts.Select(t => t.Localize(localizer)));
    }

    private static string Join(IEnumerable<string> lines) => string.Join(Environment.NewLine, lines);
}
