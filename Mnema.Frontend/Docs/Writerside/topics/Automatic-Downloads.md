# Automatic Downloads

Downloading series is great, but automatically getting new releases downloaded is even better! 
Press the bell icon on a result to start monitoring it.

<note>
    You can set up the same download options here, as with a manual download
</note>

<warning>
    Ensure <code>Format</code> and <code>Content Format</code> are correct, or files may not be imported 
</warning>

![monitored_series_new.png](monitored_series_new.png)

## How it works

Every 15m Mnema retrieves all recently updated chapters/releases/... from every provider you're monitoring at least one series on.

For Nyaa, it checks the title of the torrent against the `Valid Titles`, and its content to decide if there are any files you want.
[Release profiles](Release-Profiles.md) then decide which files are good enough, which release is the best one, and if a file you already have should be upgraded.

All others start a download if the series matches, and the chapter is not ignored.

## Automatic search

The check above only sees new releases. To get older ones, press **Auto search** on the [series' page](Monitored-Series.md#series-page),
or turn on **Search for missing releases** when adding a series. You can follow the progress in the activity menu.

Mnema searches Nyaa for the title (or its override, if set) and every one of the `Valid Titles`, and downloads the best release for each missing volume according to the
[release profile](Release-Profiles.md). Files you already have are not upgraded, and releases without seeders are skipped.

Use the smaller button next to **Auto search** to search with other titles instead. This helps to find grouped downloads, which are not named after the series.
Titles you use often can be saved as `Search presets` in the [server settings](Settings.md).

If the metadata of a series has no volumes or chapters, Mnema does not know what is missing. Everything that is not on disk yet is downloaded instead.
Turn on `Allow chapter downloads` for the series if it is released per chapter.

<note>
    Only available for series that download from Nyaa, and have no external id
</note>

## Manual search

Press **Search** on the series' page to pick what to download yourself. Mnema opens every release that matches, including grouped releases, and lists the files that belong to the series.
The best file for each volume or chapter is marked as recommended.

The newest releases are shown first. Press **Search more** to go further back.

The smaller button next to **Search** searches with other titles, just like auto search.

## History

The **History** tab on the downloads page lists everything Mnema downloaded, including downloads you started yourself and uploads.
Search by release or series, or filter by status.

| Status    | Meaning                                                                    |
|-----------|----------------------------------------------------------------------------|
| Pending   | Queued, downloading, or waiting to be imported                             |
| Imported  | Its files were added to your library                                       |
| Failed    | The download or import went wrong, open the release to see why             |
| Cancelled | The download was stopped, or there was nothing in it to download           |

Open a release to see its original files, what they were saved as, and what happened to each of them. `Replaced` means a newer file took its place,
`Skipped` that the file was not needed.

A release in the history is not downloaded automatically again, even if it failed. Delete it from the history to let Mnema consider it again, if it is still present
in the next check. Files in your library are kept.

An automatic search may use a release that was imported before again, I.e. to get another volume from a pack.

<note>
    Deleting an imported torrent also makes Mnema forget where its files came from, so they can no longer be <a href="Release-Profiles.md" anchor="upgrades">upgraded</a>.
</note>

