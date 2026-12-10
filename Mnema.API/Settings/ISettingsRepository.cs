using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Mnema.Models.DTOs;
using Mnema.Models.Entities;

namespace Mnema.API.Settings;

public interface ISettingsRepository
{
    void Add(ServerSetting setting);
    void Update(ServerSetting setting);
    void Update(Preferences preferences);

    Task<ServerSetting?> GetSettingAsync(string key, CancellationToken ct = default);
    Task<IList<ServerSetting>> GetSettingsAsync(CancellationToken ct = default);
    Task<Preferences> GetPreferencesAsync(CancellationToken ct = default);
}
