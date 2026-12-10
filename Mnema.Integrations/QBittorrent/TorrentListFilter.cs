namespace Mnema.Integrations.QBittorrent;

public enum TorrentListFilter
{
    All,
    Downloading,
    Completed,
    Paused,
    Active,
    Inactive,
    Seeding,
    Resumed,
    Errored,
    Stalled,
    StalledUploading,
    StalledDownloading,
}
