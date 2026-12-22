# Release Profiles

The same volume is often released more than once. Release profiles decide which torrent files Mnema may download automatically,
which one it prefers, and whether a file you already have should be replaced by a better one.

You can manage them in settings, under **Release profiles**. And assign [Monitored Series](Monitored-Series.md) one on their page.

<note>
    Release profiles are only used for torrents (Nyaa). Without any profile every file is accepted, and nothing is upgraded.
</note>

## Scores

Every file is assigned a score, equal to the sum of all matching rules score.

| Option             | Description                                                                                 |
|--------------------|---------------------------------------------------------------------------------------------|
| Minimum score      | Files that score lower are not downloaded                                                   |
| Upgrade            | Allow files in your library to be replaced by one with a higher score                       |
| Until the score is | Stop upgrading once the current file has this score. Cannot be lower than the minimum score |

## Rules

A rule has one or more conditions, and only matches if **all** of them do. It then either changes the score, or rejects the file.
A rejected file is never downloaded automatically, no matter its score. Rules can be turned off without deleting them.

| Field              | Looks at                                              | Comparisons               |
|--------------------|-------------------------------------------------------|---------------------------|
| Name               | The file name and the release title, either may match | contains, matches regex   |
| File name only     | The name of the file inside the torrent               | contains, matches regex   |
| Release title only | The title of the torrent                              | contains, matches regex   |
| Group              | The release groups found in the name                  | is, matches regex         |
| Source             | Digital, Digital compilation, or Unknown              | is                        |
| File size          | The size of the file in MB                            | is between                |

Every comparison can be inverted (I.e. `does not contain`). If you give several values, only one of them has to match. Casing is ignored.
Leave one side of the file size empty for no limit.

### Example

With a minimum score of 0, and upgrades until a score of 100:

| Rule              | Condition                      | Effect |
|-------------------|--------------------------------|--------|
| Preferred group   | Group is `1r0n`                | +100   |
| Digital           | Source is Digital              | +10    |
| No compilations   | Source is Digital compilation  | reject |

A digital file from another group scores 10 and is downloaded. Once `1r0n` releases the same volume it scores 110, and replaces the first file. After that nothing replaces it anymore, as 110 is past the score to upgrade until.

## Upgrades

A file is only replaced when all of these are true:

* **Upgrade** is enabled in the profile
* The new file scores higher, and the current one has not reached the score to upgrade until. A current file that the profile rejects is always replaced by an accepted one
* The new file has everything the current one has. A single chapter never replaces a full volume
* Mnema knows which torrent the current file came from

Current files are scored with the profile as it is now, not as it was when they were downloaded. The check is repeated right before importing,
and if the new file turns out to be damaged the current one is kept.

<note>
    Files that were already in your library, were uploaded, came from another provider, or were combined into a volume have no known torrent, and are not upgraded.
    The same goes for files whose release you deleted from the <a href="Automatic-Downloads.md" anchor="history">history</a>.
</note>

### Setting the release yourself

If you know which release your files came from, you can tell Mnema so they can be upgraded as well. Open the menu on the [series' page](Monitored-Series.md#series-page)
and select **Set release**. Enter the title of the torrent, and select the files that are from it.

Files without a known release are selected by default. Turn off **Only files without a release** to see which release the others came from, or to correct it.
