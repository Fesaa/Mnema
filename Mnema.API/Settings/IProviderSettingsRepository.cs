using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Mnema.Models.DTOs.UI;
using Mnema.Models.Entities;
using Mnema.Models.Enums;

namespace Mnema.API.Settings;

public interface IProviderSettingsRepository
{
    Task<ProviderSettings> GetSettingsForProvider(Provider provider, CancellationToken ct);
    Task<List<ProviderSettings>> GetAllSettings(CancellationToken ct);

    void Update(ProviderSettings settings);
    void Add(ProviderSettings settings);
    void Remove(ProviderSettings settings);
}
