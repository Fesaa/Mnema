using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Localization;

namespace Mnema.API.Localization;

public interface ILocalizationService
{
    const string DefaultLanguage = "en";

    IReadOnlyList<Language> Languages { get; }

    Task<string> GetLanguageAsync(CancellationToken ct = default);

    Task<IStringLocalizer> GetLocalizerAsync(CancellationToken ct = default);
}

public sealed record Language(string Code, string Name);
