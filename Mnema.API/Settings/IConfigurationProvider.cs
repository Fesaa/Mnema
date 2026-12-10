using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Mnema.Models.DTOs.UI;

namespace Mnema.API.Settings;

public interface IConfigurationProvider
{
    Task<List<FormFieldDefinition>> GetFormControls(CancellationToken cancellationToken);
    Task ReloadConfiguration(CancellationToken cancellationToken);
}
