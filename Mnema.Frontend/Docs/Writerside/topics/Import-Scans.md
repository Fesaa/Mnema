# Import Scans

You may already have had a library before you set up Mnema. To help you import your existing series Mnema can scan a directory,
or read the series from an integration (currently [Kavita](Connections.md#kavita)) for you.
After running a scan, you'll see a quick overview pop up on the import scan page. Showing you how many series you need to process.

When starting a new scan you pick where to import from. The directory option is always there, integrations show up once configured.

![import_scans_menu.png](import_scans_menu.png)

## Scanner

The scanner is a very simple recursive process:

1) For the current directory, check if it contains any files at its root.
2) No ⇒ Get all subdirectories and repeat from step 1)
3) Yes ⇒ Assume this directory is a series and parse.

## Parser

The parser for each series is very, again, simple
1) Are all files in the directory of the same type (cbz or epub)
2) No ⇒ Error, Yes ⇒ continue
3) Parse metadata out of the first file
4) Parse upstream metadata ids (Hardcover, MangaBaka). If none are found, try to find the MangaBaka id from the AniList or MyAnimeList id
5) If the series is already monitored, mark it as already monitored, otherwise queue it

After a scan has finished, you can open the scan in the UI. And complete the information for all found series.

![scan_overview.png](scan_overview.png)

## Import from Kavita

Pick Kavita as the source, and select the libraries to import.

For every series Mnema looks for an id to link it to its metadata:

1) Kavita knows the MangaBaka or Hardcover id, or an AniList or MyAnimeList id Mnema can turn into a MangaBaka id ⇒ **Yes**
2) Not found, but exactly one MangaBaka series has the same title ⇒ **Probably**, as it is only a guess (Unless confident title matches is on)
3) Otherwise ⇒ **No**, link it yourself or import it manually

Series that are already monitored are marked as such and left alone. Where the series lives is taken from its folder in Kavita,
translated with your [path mappings](Connections.md#kavita). If the folder is not named after the series, the folder name is
kept as the series' [directory name](Monitored-Series.md#directory-name).

<warning>
    Series Kavita reports no folder for cannot be imported automatically. If Kavita and Mnema see your files at different paths,
    set up the path mappings first, or the directories will be wrong.
</warning>

### Actions

| Action      | When                                           | Result                                                              |
|-------------|------------------------------------------------|---------------------------------------------------------------------|
| Import      | The series has a Hardcover or Mangabaka id     | Create a monitored series automatically from the available metadata |
| Confirm     | The guessed MangaBaka id is correct            | The series is marked as *Yes*, ready to import                      |
| Import...   | Missing metadata, or in need of custom options | Open the monitor series modal for full customizability              |
| Reject      | You do not want to import this series          | Marked as rejected, use Restore to bring it back                    |
| Skip        | You do not want to process this series now     | Moved to the back of the list                                       |

The content and file format of the new series come from the source: the file extension for a directory, the library type for Kavita.

### Errors

When a series cannot be imported, an error will appear in the errors tab. For Kavita this is a series that could not be read.

| Action      | When                                                      | Result                                                       |
|-------------|-----------------------------------------------------------|--------------------------------------------------------------|
| Open Folder | You want to view the failed directories content           | Open directory modal showing files                           |
| Dismiss     | You do not want to deal with the error                    | Deletes the error                                            |
| Retry       | You have resolved the error, and the import can try again | The error is removed, the directy tries to be imported again |
