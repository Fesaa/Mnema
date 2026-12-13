using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Mnema.Common;
using Mnema.Models.DTOs;
using Mnema.Models.DTOs.External;
using Mnema.Models.DTOs.UI;

namespace Mnema.API.Settings;

public interface IConfigurationProvider
{
    Task<List<FormFieldDefinition>> GetFormControls(CancellationToken cancellationToken);

    Task<ConfigurationValidationResponseDto> ValidateConfiguration(MetadataBag metadata, CancellationToken cancellationToken)
    {
        return Task.FromResult(new ConfigurationValidationResponseDto(true));
    }

    Task ReloadConfiguration(CancellationToken cancellationToken);
}
