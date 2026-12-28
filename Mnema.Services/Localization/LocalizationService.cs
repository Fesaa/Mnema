using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Mnema.API.Localization;
using Mnema.API.Settings;

namespace Mnema.Services.Localization;

internal class LocalizationService(IServiceScopeFactory scopeFactory) : ILocalizationService
{
    private const string ResourcePrefix = "Languages/";
    private const string ResourceSuffix = ".json";
    private const string LanguageNameKey = "language";

    private static readonly Lazy<IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>> Texts = new(LoadTexts);

    public IReadOnlyList<Language> Languages { get; } = Texts.Value
        .Select(l => new Language(l.Key, l.Value.GetValueOrDefault(LanguageNameKey, l.Key)))
        .OrderBy(l => l.Name, StringComparer.Ordinal)
        .ToList();

    public async Task<string> GetLanguageAsync(CancellationToken ct = default)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var settingsService = scope.ServiceProvider.GetRequiredService<ISettingsService>();

        var language = await settingsService.GetSettingAsync(ServerSettingKeys.Language, ct);
        return Texts.Value.ContainsKey(language) ? language : ILocalizationService.DefaultLanguage;
    }

    public async Task<IStringLocalizer> GetLocalizerAsync(CancellationToken ct = default)
    {
        return ForLanguage(await GetLanguageAsync(ct));
    }

    private static JsonStringLocalizer ForLanguage(string language)
    {
        return new JsonStringLocalizer(Texts.Value[language], Texts.Value[ILocalizationService.DefaultLanguage]);
    }

    private static IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> LoadTexts()
    {
        var assembly = Assembly.GetExecutingAssembly();

        return assembly.GetManifestResourceNames()
            .Where(name => name.StartsWith(ResourcePrefix) && name.EndsWith(ResourceSuffix))
            .ToDictionary(
                name => name[ResourcePrefix.Length..^ResourceSuffix.Length],
                name =>
                {
                    using var stream = assembly.GetManifestResourceStream(name)
                                       ?? throw new FileNotFoundException($"Missing language {name}");
                    using var json = JsonDocument.Parse(stream);

                    var texts = new Dictionary<string, string>();
                    Flatten(json.RootElement, string.Empty, texts);
                    return (IReadOnlyDictionary<string, string>)texts;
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
