using System;
using System.Threading;
using System.Threading.Tasks;
using Mnema.API.Content.Downloads;
using Mnema.API.Metrics;
using Mnema.Common.Metrics;
using Mnema.Models.DTOs.Content;
using Mnema.Providers.Managers.Publication;
using Mnema.Providers.Managers.QBit;

namespace Mnema.Providers.Cleanup;

/// <summary>
/// The general cleanup service, that decides which specific implementation to use. Registered without a key
/// </summary>
internal class CleanupService(
    RawFileCleanupService rawFileCleanupService,
    PublicationCleanupService publicationCleanupService,
    DownloadMetrics downloadMetrics
    ): ICleanupService
{
    public Task CleanupAsync(IContent content, CancellationToken cancellationToken = default)
    {
        return MnemaMetrics.TimeAsync(
            () => CleanupContentAsync(content, cancellationToken),
            (ex, elapsed) => downloadMetrics.RecordCleanup(content.Request.Provider, ex, elapsed));
    }

    private async Task CleanupContentAsync(IContent content, CancellationToken cancellationToken)
    {
        switch (content)
        {
            case Publication publication:
                await publicationCleanupService.CleanupAsync(publication, cancellationToken);
                return;
            case ExternalDownloadContent torrent:
                await rawFileCleanupService.CleanupAsync(torrent, cancellationToken);
                return;
        }

        throw new ArgumentOutOfRangeException(nameof(content), $"No matching cleanup service found for {content.GetType()}");
    }
}
