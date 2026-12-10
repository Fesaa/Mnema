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
}
