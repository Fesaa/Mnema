using System.Collections.Generic;

namespace Mnema.API.Scheduling;

public static class HangfireQueue
{
    private const string Default = "default";
    public const string TorrentCleanup = "torrent-cleanup-queue";
    public const string TorrentDownload = "torrent-download-queue";
    public const string ImportRunQueue = "import-run-queue";

    public static readonly IReadOnlyList<string> Queues =
    [
        Default,
        TorrentCleanup,
        TorrentDownload,
        ImportRunQueue
    ];
}
