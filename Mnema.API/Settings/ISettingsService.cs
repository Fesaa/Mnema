using System.Threading;
using System.Threading.Tasks;
using Mnema.Common;
using Mnema.Models.DTOs;

namespace Mnema.API.Settings;

public interface ISettingsService
{
    Task UpdatePreferences(PreferencesDto dto, CancellationToken cancellationToken);

    Task<T> GetSettingAsync<T>(IMetadataKey<T> key, CancellationToken ct = default);
    Task SetSettingAsync<T>(IMetadataKey<T> key, T value, CancellationToken ct = default);

    Task<ServerSettingsDto> GetSettingsAsync(CancellationToken ct = default);
    Task SaveSettingsAsync(UpdateServerSettingsDto settings, CancellationToken ct = default);
}
