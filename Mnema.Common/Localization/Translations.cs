using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using Microsoft.Extensions.Localization;

namespace Mnema.Common.Localization;

public static class Translations
{
    public const string DefaultLanguage = "en";

    private const string LanguageNameKey = "language";
    private const string ResourcePrefix = "Languages/";
    private const string ResourceSuffix = ".json";

    private static readonly Lazy<IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>> Texts = new(LoadTexts);

    public static IEnumerable<string> Languages => Texts.Value.Keys;

    public static IStringLocalizer Default => ForLanguage(DefaultLanguage);

    public static string LanguageName(string language) => Texts.Value[language].GetValueOrDefault(LanguageNameKey, language);

    public static bool HasLanguage(string language) => Texts.Value.ContainsKey(language);

    public static IStringLocalizer ForLanguage(string language)
    {
        return new JsonStringLocalizer(Texts.Value[language], Texts.Value[DefaultLanguage]);
    }

    private static IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> LoadTexts()
    {
        var assembly = Assembly.GetExecutingAssembly();

        return assembly.GetManifestResourceNames()
            .Where(name => name.StartsWith(ResourcePrefix) && name.EndsWith(ResourceSuffix))
            .ToDictionary(
                name => name[ResourcePrefix.Length..^ResourceSuffix.Length], IReadOnlyDictionary<string, string> (name) =>
                {
                    using var stream = assembly.GetManifestResourceStream(name)
                                       ?? throw new FileNotFoundException($"Missing language {name}");
                    using var json = JsonDocument.Parse(stream);

                    var texts = new Dictionary<string, string>();

                    Flatten(json.RootElement, string.Empty, texts);

                    return texts;
                });
    }

    private static void Flatten(JsonElement element, string prefix, Dictionary<string, string> texts)
    {
        foreach (var property in element.EnumerateObject())
        {
            if (property.Value.ValueKind == JsonValueKind.Object)
            {
                Flatten(property.Value, $"{prefix}{property.Name}.", texts);
            }
            else
            {
                texts[prefix + property.Name] = property.Value.GetString() ?? string.Empty;
            }
        }
    }
}
