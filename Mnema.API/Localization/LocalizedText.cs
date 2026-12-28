using Microsoft.Extensions.Localization;

namespace Mnema.API.Localization;

public sealed record LocalizedText(string Key, params object?[] Arguments)
{
    public string Localize(IStringLocalizer localizer)
    {
        return Arguments.Length == 0 ? localizer[Key] : localizer[Key, Arguments!];
    }
}
