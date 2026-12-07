# Integrations

Mnema works nicely, but it works better with some extra help. You can configure all third-party things on this page.

## Connections

To make Mnema integrate more nicely with others it has connections. Allowing you to delegate notifications to discord,
and kick of a series scan in Kavita after a download completes. Native notifications are also managed here as they're implemented
with the same system.

![settings_connections.png](settings_connections.png)

### Discord example

![discord_connection_example.png](discord_connection_example.png)

## Download Clients

Most provide download via a native client inside Mnema, however torrents (Nyaa) are downloaded externally. If you which to
download from a provider that uses torrents you must set up a download client.

<warning>
    If your download client is unreachable at any point, it will be locked and not used for 1h. You may unlock a download client
    on this page at any time.
</warning>

![settings_download_client.png](settings_download_client.png)

## Auth Keys

If you want to interact with the Mnema API in any way, you may create an Auth Key scoped so specific permissions

![settings_auth_keys.png](settings_auth_keys.png)
