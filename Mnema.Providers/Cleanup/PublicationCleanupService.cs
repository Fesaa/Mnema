using System.Threading;
using System.Threading.Tasks;
using Mnema.API.Content.Downloads;
using Mnema.Common.Exceptions;
using Mnema.Models.DTOs.Content;
using Mnema.Models.Enums;
using Mnema.Providers.Managers.Publication;

namespace Mnema.Providers.Cleanup;

internal class PublicationCleanupService(RawFileCleanupService fileCleanupService): ICleanupService
{
    public async Task CleanupAsync(IContent content, CancellationToken cancellationToken = default)
    {
        if (content is not Publication publication)
            throw new MnemaException($"{nameof(PublicationCleanupService)} cannot cleanup {content.GetType()}");

        if (publication.Request.Provider.IsDirectDownload())
        {
            await fileCleanupService.CleanupAsync(publication, cancellationToken);
            publication.NotifyFinished();
            return;
        }

        await publication.Cleanup();
    }
}
