using System.Threading;
using System.Threading.Tasks;
using Mnema.Common;
using Mnema.Models.DTOs.UI;

namespace Mnema.API.Content.Scanning;

public interface IIntegrationImporter
{
    Task<FormDefinition> GetImportForm(CancellationToken cancellationToken);

    Task Validate(MetadataBag metadata, CancellationToken cancellationToken);

    Task Import(MetadataBag metadata, CancellationToken cancellationToken);
}
