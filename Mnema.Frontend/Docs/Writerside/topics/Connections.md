# Integrations

Mnema works nicely, but it works better with some extra help. You can configure all third-party things on this page.

## Integrations

Integrations are the external services Mnema talks to, each is configured once.

### Kavita

Kavita is configured with the url and API key of your server. The url must start with `http://` or `https://`.
Mnema uses it to start a scan after a download completes, after files of a monitored series are renamed, and to
[import your existing series](Import-Scans.md#import-from-kavita).

**Scan after rename** (enabled by default) asks Kavita to start a scan after renaming files. 

If Kavita sees your files at a different path than Mnema does (i.e. different Docker mounts), add **Path mappings**. Each mapping
has the path in Kavita, and the matching full path in Mnema. The most specific mapping wins.

| Kavita path | Mnema path    |
|-------------|---------------|
| `/manga`    | `/data/manga` |

<warning>
    If Kavita is unreachable, or rejects the url or API key, the integration will be locked and not used for 1h. You may
    unlock it on the integrations page at any time.
</warning>

### qBittorrent

Most providers download via a native client inside Mnema, however torrents (Nyaa) are downloaded externally by qBittorrent.
To download from a provider that uses torrents you must set up the qBittorrent integration with the URL of its web UI
(it must be reachable from Mnema), and an API key.

<note>
    Mnema authenticates with an API key, which requires qBittorrent <b>5.2.0</b> or newer (WebAPI 2.14.1). Create a key in qBittorrent under <code>Options &gt; WebUI &gt; API Key</code>.

</note>

Use the validate button when editing the integration to check the URL and key before saving.

Mnema adds its torrents to qBittorrent with the category `Mnema` and a tag for the provider, and tells qBittorrent where to
save them. So qBittorrent must see your download directory at the same path as Mnema does (i.e. mount it identically when using Docker).

<warning>
    If qBittorrent is unreachable at any point, the integration will be locked and not used for 1h. You may unlock it
    on the integrations page at any time.
</warning>

### Madokami

Madokami requires an account. Set the username and password of it in the Madokami integration, or nothing will be downloaded from it.

## Connections

To make Mnema integrate more nicely with others it has connections. Allowing you to delegate notifications to discord,
and kick of a series scan in Kavita after a download completes. Native notifications are also managed here as they're implemented
with the same system.

![settings_connections.png](settings_connections.png)

### Discord example

![discord_connection_example.png](discord_connection_example.png)

## Auth Keys

If you want to interact with the Mnema API in any way, you may create an Auth Key scoped so specific permissions

![settings_auth_keys.png](settings_auth_keys.png)
