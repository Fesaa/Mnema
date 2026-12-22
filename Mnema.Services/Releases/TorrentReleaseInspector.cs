using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Mnema.API.Content.Parsing;
using Mnema.API.Content.Scanning;
using Mnema.Common.Extensions;
using Mnema.Models.DTOs.Content;
using Mnema.Models.Enums;
using Mnema.Services.Extensions;

namespace Mnema.Services.Releases;

internal sealed record TorrentRelease(FeedRelease Release, List<TorrentFile> Files);

internal class TorrentReleaseInspector(IScannerService scannerService, IParserService parserService)
{
    public async Task<TorrentRelease> Open(FeedRelease release, CancellationToken cancellationToken)
    {
        var torrent = await scannerService.ParseTorrentFile(release.DownloadUrl, cancellationToken);

        return new TorrentRelease(release, torrent.Files);
    }

    public async Task<List<TorrentRelease>> OpenGrouped(FeedRelease release, CancellationToken cancellationToken)
    {
        var torrent = await scannerService.ParseTorrentFile(release.DownloadUrl, cancellationToken);

        return torrent.Files
            .Select(f =>
            {
                var contentFormat = f.FileName.GetFileType().ContentFormatFromFileExt();
                return contentFormat == null ? null : parserService.FullParse(f.FileName, contentFormat.Value);
            })
            .WhereNotNull()
            .GroupMergingSeries()
            .Where(g => g.Series.Count > 0)
            .Select(g =>
            {
                var fileNames = g.Items.Select(i => i.Input).ToHashSet();

                return new TorrentRelease(new FeedRelease
                {
                    ReleaseId = $"{release.ReleaseId}#{g.Series[0].ToNormalized()}",
                    ContentId = release.ReleaseId,
                    ReleaseName = release.ReleaseName,
                    ContentName = g.Items.MaxBy(i => i.Chapter.MaxNumber)!.Input,
                    ReleaseDate = release.ReleaseDate,
                    DownloadUrl = release.DownloadUrl,
                    Provider = release.Provider,
                    IsGroupedRelease = true,
                    Seeders = release.Seeders,
                }, torrent.Files.Where(f => fileNames.Contains(f.FileName)).ToList());
            })
            .ToList();
    }
}
