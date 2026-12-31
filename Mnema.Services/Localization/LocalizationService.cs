using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Mnema.API.Localization;
using Mnema.API.Settings;
using Mnema.Common.Localization;

namespace Mnema.Services.Localization;

internal class LocalizationService(IServiceScopeFactory scopeFactory) : ILocalizationService
{
    public IReadOnlyList<Language> Languages { get; } = Translations.Languages
        .Select(code => new Language(code, Translations.LanguageName(code)))
        .OrderBy(l => l.Name, StringComparer.Ordinal)
        .ToList();

    public async Task<string> GetLanguageAsync(CancellationToken ct = default)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var settingsService = scope.ServiceProvider.GetRequiredService<ISettingsService>();

        var language = await settingsService.GetSettingAsync(ServerSettingKeys.Language, ct);
        return Translations.HasLanguage(language) ? language : ILocalizationService.DefaultLanguage;
    }

    public async Task<IStringLocalizer> GetLocalizerAsync(CancellationToken ct = default)
    {
        return Translations.ForLanguage(await GetLanguageAsync(ct));
    }
}
