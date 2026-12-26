# Providers

Mnema supports downloading from a select few sources (providers). These are 100% based on whatever I need to download from,
you are however free to PR in support for any at any time.

## Provider Settings

You can fully disable a provider from allowing automatic downloads (skips in Monitored Series). Or require manual confirmation
before a download starts. These (and maybe more in the future) can be configured form the provider settings page.

## Supported Providers

### Nyaa

Downloading from Nyaa requires the [qBittorrent integration](Connections.md#qbittorrent) to be set up, and will parse releases for matching `Valid Titles` in monitored series.
It is recommended you have `Hardcover` and/or `Mangabaka` ids linked. Leave external id empty, series with one are skipped.

Use [release profiles](Release-Profiles.md) to choose which releases you prefer, and to upgrade files once a better one is released.

Torrents matching to a list of naming conversions will be considered a grouped release. And will parse the files inside
as separate series. Multi-month grouped releases, such as `Monthly ... Volumes Update - September-October 2026`, are recognized too.

<note>
    Only full volumes are downloaded by default. Enable <b>Allow chapter downloads</b> in the advanced settings of the series if you want separate chapters as well
</note>

### Mangadex

Everything is supported.

### Webtoons

Everything is supported. Just two remarks, loading info for fresh downloads is super slow due to their pagination. Recently updated is fake
and simply loads latest uploads for each monitored series

### Dynasty

Everything is supported. Chapters can also be downloaded on their own (OneShots support).

### Madokami

Supported, with enriched metadata from Mangabaka & Hardcover. No metadata is taken from Madokami apart from the titles. 

Each directory is a separate series, Mnema will <strong>NOT</strong> recursive traverse directories at any point. Files in the directory are downloaded
one by one. And then processed once they're all downloaded.

It is important you select the correct (content) format for all features to work. It is recommended to assign a metadata id.

<warning>
    Madokami requires an account. Set your username and password in the [provider settings](#provider-settings) of Madokami, or nothing will be downloaded from it
</warning>

### TopManhuaFan

Works, but rate limits tend to mess up large downloads. Might be removed in the future. I do not use it 

## Adding a provider

Want to add support for a new provider? See [how to add a provider](Contributing.md#adding-a-provider), and [its settings](Contributing.md#adding-provider-settings).
