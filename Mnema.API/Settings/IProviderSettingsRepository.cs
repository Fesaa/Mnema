using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Mnema.Common;
using Mnema.Models.DTOs.UI;
using Mnema.Models.Entities;
using Mnema.Models.Enums;

namespace Mnema.API.Settings;

public interface IProviderSettingsRepository
{
    Task<ProviderSettings> GetSettingsForProvider(Provider provider, CancellationToken ct);
    Task<List<ProviderSettings>> GetAllSettings(CancellationToken ct);
    /// <summary>
    /// Only includes providers that can be configured, obsolete ones and <see cref="Provider.GenericFile"/> are left out
    /// </summary>
    Task<PagedList<ProviderSettings>> GetSettingsPaged(PaginationParams paginationParams, CancellationToken ct);

    void Update(ProviderSettings settings);
    void Add(ProviderSettings settings);
    void Remove(ProviderSettings settings);
}
