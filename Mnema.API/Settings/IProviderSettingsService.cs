using System.Threading;
using System.Threading.Tasks;
using Mnema.Common;
using Mnema.Models.DTOs.UI;
using Mnema.Models.Enums;

namespace Mnema.API.Settings;

public interface IProviderSettingsService
{
    Task UpdateSettings(Provider provider, MetadataBag settings, CancellationToken ct);
    Task<FormDefinition> GetSettingsForm(Provider provider, CancellationToken ct);

    /// <summary>
    /// If all required settings of the provider have a value
    /// </summary>
    Task<bool> IsConfigured(Provider provider, CancellationToken ct);
}
