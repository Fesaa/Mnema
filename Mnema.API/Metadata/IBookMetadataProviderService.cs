using System.Threading;
using System.Threading.Tasks;
using Mnema.Common;
using Mnema.Models.Publication;

namespace Mnema.API.Metadata;

public interface IBookMetadataProviderService
{
    Task<Series?> GetBook(string externalId, MetadataBag metadata, CancellationToken cancellationToken);
}
